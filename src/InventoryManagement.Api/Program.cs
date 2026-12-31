using Delivery.Application.Interfaces;
using Delivery.Infrastructure;
using Delivery.Presentation.Controllers;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.Interfaces;
using Fulfillment.Infrastructure;
using Fulfillment.Presentation.Controllers;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure;
using Identity.Presentation.Controllers;
using Inventory.Infrastructure;
using Inventory.Presentation.Controllers;
using BuildingBlocks.Application.Caching;
using InventoryManagement.Api.Authorization;
using InventoryManagement.Api.Caching;
using InventoryManagement.Api.Errors;
using InventoryManagement.Api.HealthChecks;
using InventoryManagement.Api.Integrations;
using InventoryManagement.Api.Middleware;
using InventoryManagement.Api.SystemDashboard;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;
using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.OpenApi;
using Organization.Infrastructure;
using Planning.Infrastructure;
using Planning.Presentation.Controllers;
using Reporting.Infrastructure;
using Reporting.Presentation.Controllers;
using Requisitions.Application.Interfaces;
using Requisitions.Infrastructure;
using Requisitions.Presentation.Controllers;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Approvals.Application.Contracts;
using Approvals.Infrastructure;
using Approvals.Presentation.Controllers;
using BuildingBlocks.Application.Security;
using BuildingBlocks.Application.Spreadsheets;
using Identity.Infrastructure.Persistence;
using InventoryManagement.Api.BackgroundServices;
using InventoryManagement.Api.Integrations.SettingsSpreadsheets;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Navigation.Infrastructure;
using Navigation.Infrastructure.Persistence;
using Navigation.Application.Services;
using Navigation.Presentation.Controllers;
using Notifications.Application.Contracts;
using Notifications.Infrastructure;
using Notifications.Presentation.Controllers;
using Notifications.Presentation.Hubs;
using Search.Application.Interfaces;
using Search.Application.Services;
using Search.Presentation.Controllers;
using System.Text.Json;


var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // Loopback proxies are trusted by default. Additional reverse proxies are
    // configured through ReverseProxy:KnownProxies (IP addresses) and
    // ReverseProxy:KnownNetworks (CIDR ranges, for example 172.28.0.0/16).
    var knownProxies = builder.Configuration
        .GetSection("ReverseProxy:KnownProxies")
        .Get<string[]>() ?? [];

    foreach (var proxy in knownProxies)
    {
        if (IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }

    var knownNetworks = builder.Configuration
        .GetSection("ReverseProxy:KnownNetworks")
        .Get<string[]>() ?? [];

    foreach (var network in knownNetworks)
    {
        if (System.Net.IPNetwork.TryParse(network, out var parsedNetwork))
        {
            options.KnownIPNetworks.Add(parsedNetwork);
        }
    }
});

var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
var redisConfigured = !string.IsNullOrWhiteSpace(redisConnectionString);

if (redisConfigured)
{
    var redisOptions = ConfigurationOptions.Parse(redisConnectionString!);
    redisOptions.AbortOnConnectFail = false;

    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.ConfigurationOptions = redisOptions;
        options.InstanceName = "InventoryManagement:";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

builder.Services.AddSingleton<ICacheService, DistributedCacheService>();
builder.Services.AddScoped<SystemDashboardService>();

// Shared key ring so tokens protected by one instance (for example SignalR
// connection tokens) can be validated by another instance behind a load
// balancer. Only persisted to disk when DataProtection:KeysPath is configured.
var dataProtectionBuilder = builder.Services
    .AddDataProtection()
    .SetApplicationName("InventoryManagement");

var dataProtectionKeysPath =
    builder.Configuration["DataProtection:KeysPath"];

if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    var keysDirectory = new DirectoryInfo(dataProtectionKeysPath);
    Directory.CreateDirectory(keysDirectory.FullName);
    dataProtectionBuilder.PersistKeysToFileSystem(keysDirectory);
}

var healthChecksBuilder = builder.Services
    .AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sqlserver", tags: ["ready"]);

if (redisConfigured)
{
    healthChecksBuilder.AddCheck<RedisCacheHealthCheck>(
        "redis",
        tags: ["ready"]);
}

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
        httpContext =>
        {
            if (httpContext.Request.Path.StartsWithSegments("/health"))
            {
                return RateLimitPartition.GetNoLimiter("health");
            }

            var partitionKey = httpContext.User.Identity?.IsAuthenticated == true
                ? $"user:{httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? httpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                    ?? GetClientIp(httpContext)}"
                : $"ip:{GetClientIp(httpContext)}";

            return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

    options.AddPolicy("auth", httpContext =>
    {
        var partitionKey = $"auth-ip:{GetClientIp(httpContext)}";

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds)
                    .ToString(CultureInfo.InvariantCulture);
        }

        await Results.Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many requests.",
                detail: "Too many requests. Please try again later.",
                extensions: new Dictionary<string, object?>
                {
                    ["traceId"] = context.HttpContext.TraceIdentifier
                })
            .ExecuteAsync(context.HttpContext);
    };
});

builder.Services.AddCors(options =>
{
    var allowedOrigins = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? [];

    options.AddPolicy("Frontend", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });

    options.AddPolicy(UsersController.SessionCorsPolicy, policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .WithMethods("POST")
                .AllowCredentials();
        }
    });
});


builder.Services
    .AddControllers()
    .AddApplicationPart(
        typeof(Organization.Presentation.Controllers.DepartmentsController).Assembly)
    .AddApplicationPart(
        typeof(FiscalYearsController).Assembly)
    .AddApplicationPart(
        typeof(RequisitionsController).Assembly)
    .AddApplicationPart(
        typeof(InventoryItemsController).Assembly)
    .AddApplicationPart(
        typeof(DeliveryController).Assembly)
    .AddApplicationPart(
        typeof(ReportingController).Assembly)
    .AddApplicationPart(
        typeof(UsersController).Assembly)
    .AddApplicationPart(
        typeof(RolesController).Assembly)
    .AddApplicationPart(
        typeof(ApprovalWorkflowsController).Assembly)
    .AddApplicationPart(
        typeof(MenuItemsController).Assembly)
    .AddApplicationPart(
        typeof(SearchController).Assembly)
    .AddApplicationPart(
        typeof(FulfillmentController).Assembly)
    .AddApplicationPart(
        typeof(NotificationsController).Assembly);

var signalRBuilder = builder.Services
    .AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy =
            JsonNamingPolicy.CamelCase;
    });

if (redisConfigured)
{
    signalRBuilder.AddStackExchangeRedis(redisConnectionString!, options =>
    {
        options.Configuration.AbortOnConnectFail = false;
        options.Configuration.ChannelPrefix =
            RedisChannel.Literal("InventoryManagement");
    });
}

// SignalR userId must match the GUID string used by targeted server pushes.
builder.Services.AddSingleton<IUserIdProvider, SubClaimUserIdProvider>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT access token."
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddOrganizationInfrastructure(builder.Configuration);
builder.Services.AddPlanningInfrastructure(builder.Configuration);
builder.Services.AddRequisitionsInfrastructure(builder.Configuration);
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionOverviewQuery, RequisitionOverviewQuery>();
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionListQuery, RequisitionListQuery>();
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionTrackingQuery, RequisitionTrackingQuery>();
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionSlipQuery, RequisitionSlipQuery>();
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionHistoryQuery, RequisitionHistoryQuery>();
builder.Services.AddInventoryInfrastructure(builder.Configuration);
builder.Services.AddDeliveryInfrastructure(builder.Configuration);
builder.Services.AddReportingInfrastructure(builder.Configuration);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddApprovalsInfrastructure(builder.Configuration);
builder.Services.AddNavigationInfrastructure(builder.Configuration);
builder.Services.AddFulfillmentInfrastructure(builder.Configuration);
builder.Services.AddNotificationsInfrastructure(builder.Configuration);
builder.Services.AddScoped<NotificationRecipientDirectory>();
builder.Services.AddScoped<INotificationRecipientDirectory>(provider =>
    provider.GetRequiredService<NotificationRecipientDirectory>());
builder.Services.AddScoped<INotificationRoleRecipientDirectory>(provider =>
    provider.GetRequiredService<NotificationRecipientDirectory>());
builder.Services.AddScoped<
    INotificationRealtimePublisher,
    SignalRNotificationRealtimePublisher>();
builder.Services.AddScoped<PpmpNotificationDispatcher>(provider =>
    new PpmpNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<ILogger<PpmpNotificationDispatcher>>(),
        provider.GetRequiredService<INotificationRoleRecipientDirectory>(),
        provider.GetRequiredService<IApprovalOrganizationDirectory>()));
builder.Services.AddScoped<RequisitionNotificationDispatcher>(provider =>
    new RequisitionNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<ILogger<RequisitionNotificationDispatcher>>(),
        provider.GetRequiredService<INotificationRoleRecipientDirectory>(),
        provider.GetRequiredService<IApprovalOrganizationDirectory>(),
        provider.GetRequiredService<Requisitions.Application.Contracts.IProcessingDepartmentDirectory>(),
        provider.GetRequiredService<NotificationRecipientDirectory>()));
builder.Services.AddScoped<FulfillmentNotificationDispatcher>(provider =>
    new FulfillmentNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<NotificationRecipientDirectory>(),
        provider.GetRequiredService<ILogger<FulfillmentNotificationDispatcher>>(),
        provider.GetRequiredService<Requisitions.Application.Contracts.IRequisitionFulfillmentNotificationSink>()));
builder.Services.AddScoped<Fulfillment.Application.Contracts.IFulfillmentNotificationSink>(provider =>
    provider.GetRequiredService<FulfillmentNotificationDispatcher>());
builder.Services.AddScoped<RequisitionFulfillmentNotificationDispatcher>(provider =>
    new RequisitionFulfillmentNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<Requisitions.Application.Interfaces.IRequisitionRepository>(),
        provider.GetRequiredService<ILogger<RequisitionFulfillmentNotificationDispatcher>>()));
builder.Services.AddScoped<Requisitions.Application.Contracts.IRequisitionFulfillmentNotificationSink>(provider =>
    provider.GetRequiredService<RequisitionFulfillmentNotificationDispatcher>());
builder.Services.AddScoped<DeliveryNotificationDispatcher>(provider =>
    new DeliveryNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<Requisitions.Application.Interfaces.IRequisitionRepository>(),
        provider.GetRequiredService<NotificationRecipientDirectory>(),
        provider.GetRequiredService<Delivery.Application.Contracts.IProcessingDepartmentDirectory>(),
        provider.GetRequiredService<ILogger<DeliveryNotificationDispatcher>>()));
builder.Services.AddScoped<Delivery.Application.Contracts.IDeliveryNotificationSink>(provider =>
    provider.GetRequiredService<DeliveryNotificationDispatcher>());
builder.Services.AddScoped<InventoryNotificationDispatcher>(provider =>
    new InventoryNotificationDispatcher(
        provider.GetRequiredService<INotificationService>(),
        provider.GetRequiredService<NotificationRecipientDirectory>(),
        provider.GetRequiredService<ILogger<InventoryNotificationDispatcher>>()));
builder.Services.AddScoped<Inventory.Application.Contracts.IInventoryNotificationSink>(provider =>
    provider.GetRequiredService<InventoryNotificationDispatcher>());
builder.Services.AddScoped<SystemNotificationDispatcher>();
builder.Services.AddScoped<BuildingBlocks.Application.Notifications.ISystemNotificationSink>(provider =>
    provider.GetRequiredService<SystemNotificationDispatcher>());
builder.Services.AddHostedService<NotificationCleanupBackgroundService>();
builder.Services.AddScoped<ReceivingDeliverySource>();
builder.Services.AddScoped<Fulfillment.Application.Contracts.IReceivingDeliverySource>(
    provider => provider.GetRequiredService<ReceivingDeliverySource>());
builder.Services.AddScoped<Requisitions.Application.Contracts.IDeliveryReturnScope>(
    provider => provider.GetRequiredService<ReceivingDeliverySource>());
builder.Services.AddScoped<Fulfillment.Application.Contracts.IReceivingStockReturn, ReceivingStockReturn>();

builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<
    ICurrentUserAccessor,
    InventoryManagement.Api.Authorization.HttpContextCurrentUserAccessor>();


var jwtSecretKey = builder.Configuration["Jwt:SecretKey"]
    ?? throw new InvalidOperationException(
        "JWT signing key is not configured.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT issuer is not configured.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT audience is not configured.");

if (Encoding.UTF8.GetByteCount(jwtSecretKey) < 32)
{
    throw new InvalidOperationException(
        "JWT signing key must contain at least 32 bytes.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtSecretKey)),

            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,

            ValidateAudience = true,
            ValidAudience = jwtAudience,

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };


        options.Events = new JwtBearerEvents
        {
            // Browsers cannot attach an Authorization header to a WebSocket
            // handshake, so SignalR reads the access token from the query
            // string for the notifications hub only.
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];

                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments(
                        "/hubs/notifications"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var subject =
                    context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                    ?? context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                if (!Guid.TryParse(subject, out var userId))
                {
                    context.Fail("Invalid token subject.");
                    return;
                }

                var tokenId =
                    context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value
                    ?? context.Principal?.FindFirst("jti")?.Value;

                var validator = context.HttpContext.RequestServices
                    .GetRequiredService<IAccessTokenValidator>();

                var failure = await validator.ValidateAsync(
                    userId,
                    context.Principal?.FindFirst("sstamp")?.Value,
                    tokenId,
                    context.HttpContext.RequestAborted);

                if (failure is not null)
                {
                    context.Fail(failure);
                    return;
                }

                var sessionClaim = context.Principal?.FindFirst(UserSessionService.SessionClaim);
                if (sessionClaim is not null &&
                    (!Guid.TryParse(sessionClaim.Value, out var sessionId) ||
                     !await context.HttpContext.RequestServices.GetRequiredService<UserSessionService>()
                         .IsActiveAsync(sessionId, userId, context.Principal?.FindFirst("sstamp")?.Value,
                             context.HttpContext.RequestAborted)))
                {
                    context.Fail("The session has expired or has been revoked.");
                }
            }
        };

    });

builder.Services.AddSingleton<
    IAuthorizationPolicyProvider,
    PermissionPolicyProvider>();

builder.Services.AddScoped<
    IAuthorizationHandler,
    PermissionAuthorizationHandler>();

builder.Services.AddAuthorization(options =>
{
    // Every endpoint requires an authenticated user unless it explicitly opts
    // out with [AllowAnonymous] (for example the login and health endpoints).
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy("delivery-operations", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(async context => context.Resource is HttpContext httpContext &&
            await httpContext.RequestServices.GetRequiredService<IDeliveryService>()
                .CanAccessAsync(httpContext.RequestAborted)));

    options.AddPolicy("warehouse-operations", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(async context =>
        {
            if (context.Resource is not HttpContext httpContext)
                return false;

            var services = httpContext.RequestServices;
            var access = await services.GetRequiredService<IAccessContextProvider>()
                .GetAsync(httpContext.RequestAborted);
            return access?.IsSystemAdministrator == true ||
                (access?.DepartmentId is Guid departmentId &&
                 departmentId == await services.GetRequiredService<ProcessingDepartmentDirectory>()
                     .GetProcessingDepartmentIdAsync(httpContext.RequestAborted));
        }));
});

builder.Services.AddScoped<
    IRequisitionInventoryService,
    RequisitionInventoryService>();

builder.Services.AddScoped<
    Requisitions.Application.Contracts.IRequisitionIssuanceInventoryService,
    RequisitionIssuanceInventoryService>();

builder.Services.AddScoped<
    Requisitions.Application.Contracts.IRequisitionIssuanceUnitOfWork,
    RequisitionIssuanceUnitOfWork>();

builder.Services.AddScoped<
    IRequisitionPpmpService,
    RequisitionPpmpService>();

builder.Services.AddScoped<
    Requisitions.Application.Contracts.IRequisitionOrganizationDirectory,
    RequisitionOrganizationDirectory>();

builder.Services.AddScoped<
    Requisitions.Application.Contracts.IRequisitionApprovalSummaryProvider,
    RequisitionApprovalSummaryProvider>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPlanningDepartmentLookup,
    PlanningDepartmentLookup>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPlanningInventoryLookup,
    PlanningInventoryLookup>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPlanningInventoryCodeLookup,
    PlanningInventoryLookup>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPlanningEmployeeLookup,
    PlanningEmployeeLookup>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPpmpUsageProvider,
    PpmpUsageProvider>();

builder.Services.AddScoped<
    Inventory.Application.Interfaces.IInventoryItemUsageLookup,
    RequisitionItemUsageLookup>();

builder.Services.AddScoped<
    IDeliveryDispatchWorkflow,
    DeliveryDispatchService>();

builder.Services.AddScoped<
    Delivery.Application.Interfaces.IDeliveryDispatchUnitOfWork,
    DeliveryDispatchUnitOfWork>();

builder.Services.AddScoped<
    IRequisitionDeliveryLookup,
    RequisitionDeliveryLookup>();

builder.Services.AddScoped<
    IEmployeeAccountLookup,
    EmployeeAccountLookup>();

builder.Services.AddScoped<IUserSpreadsheetEmployeeLookup, EmployeeAccountLookup>();
builder.Services.AddScoped<
    Navigation.Application.Interfaces.IMenuSpreadsheetGroupLookup,
    GroupMenuAssignmentService>();
builder.Services.AddScoped<ISettingsWorkbook, ClosedXmlSettingsWorkbook>();
builder.Services.AddScoped<ISettingsImportTransaction<IdentitySpreadsheetService>,
    SettingsImportTransaction<IdentitySpreadsheetService, IdentityDbContext>>();
builder.Services.AddScoped<ISettingsImportTransaction<MenuSpreadsheetService>,
    SettingsImportTransaction<MenuSpreadsheetService, NavigationDbContext>>();

builder.Services.AddScoped<
    Organization.Application.Contracts.IEmployeeUserAccountSynchronizer,
    EmployeeUserAccountSynchronizer>();

builder.Services.AddScoped<
    IApprovalOrganizationDirectory,
    ApprovalOrganizationDirectory>();

builder.Services.AddScoped<
    IApprovalRequisitionLookup,
    ApprovalRequisitionLookup>();

builder.Services.AddScoped<
    IApprovalPpmpLookup,
    ApprovalPpmpLookup>();

builder.Services.AddScoped<
    RequisitionApprovalCoordinator>();
builder.Services.AddScoped<RequisitionApprovalUnitOfWork>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPpmpApprovalCoordinator,
    PpmpApprovalCoordinator>();

builder.Services.AddScoped<
    Planning.Application.Contracts.IPpmpApprovalAccessProvider,
    PpmpApprovalAccessProvider>();

builder.Services.AddScoped<
    GroupMenuVisibilityService>();

builder.Services.AddScoped<
    Navigation.Application.Interfaces.IGroupMenuVisibilityService,
    GroupMenuVisibilityService>();

builder.Services.AddScoped<
    Navigation.Application.Interfaces.IGroupMenuAssignmentService,
    GroupMenuAssignmentService>();

builder.Services.AddScoped<
    ISearchService,
    SearchService>();

// Centralized fulfillment adapters. The processing department designation is
// read from Organization data; nothing is hardcoded.
builder.Services.AddScoped<ProcessingDepartmentDirectory>();

builder.Services.AddScoped<
    Requisitions.Application.Contracts.IProcessingDepartmentDirectory>(
    provider => provider.GetRequiredService<ProcessingDepartmentDirectory>());

builder.Services.AddScoped<
    Fulfillment.Application.Contracts.IProcessingDepartmentDirectory>(
    provider => provider.GetRequiredService<ProcessingDepartmentDirectory>());

builder.Services.AddScoped<
    Delivery.Application.Contracts.IProcessingDepartmentDirectory>(
    provider => provider.GetRequiredService<ProcessingDepartmentDirectory>());

builder.Services.AddScoped<
    IFulfillmentRequisitionSource,
    FulfillmentRequisitionSourceAdapter>();

builder.Services.AddScoped<
    IFulfillmentApprovalLookup,
    FulfillmentApprovalLookup>();

builder.Services.AddScoped<
    IFulfillmentOrganizationDirectory,
    FulfillmentOrganizationDirectory>();

builder.Services.AddScoped<
    IFulfillmentInventoryService,
    FulfillmentInventoryService>();

builder.Services.AddScoped<
    IFulfillmentIssuanceGateway,
    FulfillmentIssuanceGateway>();

builder.Services.AddScoped<
    Fulfillment.Application.Contracts.IFulfillmentIssuanceUnitOfWork,
    FulfillmentIssuanceUnitOfWork>();

builder.Services.AddScoped<
    IFulfillmentDeliveryLookup,
    FulfillmentDeliveryLookup>();

builder.Services.AddScoped<
    IFulfillmentDashboardInventorySource,
    FulfillmentDashboardInventorySource>();

builder.Services.AddScoped<
    Delivery.Application.Contracts.IDeliveryIssuanceLookup,
    DeliveryIssuanceLookup>();

builder.Services.AddSingleton<InventoryManagement.Api.Database.DatabaseMigrationService>();

var app = builder.Build();

app.Logger.LogInformation(
    "Cache provider: {CacheProvider}",
    redisConfigured ? "Redis" : "InMemory");

app.Logger.LogInformation(
    "SignalR backplane: {SignalRBackplane}",
    redisConfigured ? "Redis" : "None");

app.UseForwardedHeaders();

app.UseExceptionHandler();

app.UseMiddleware<SecurityHeadersMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();


app.MapGet("/health", () => Results.Ok(new
{
    Status = "Healthy",
    Application = "InventoryManagement.Api",
    TimestampUtc = DateTime.UtcNow
}))
.AllowAnonymous();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = WriteHealthResponseAsync
})
.AllowAnonymous();

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync
})
.AllowAnonymous();

app.MapControllers();

app.MapHub<NotificationsHub>("/hubs/notifications", options =>
    options.CloseOnAuthenticationExpiration = true);

var databaseMigrationService =
    app.Services.GetRequiredService<
        InventoryManagement.Api.Database.DatabaseMigrationService>();

await databaseMigrationService.MigrateAsync(
    app.Lifetime.ApplicationStopping);

app.Run();

static string GetClientIp(HttpContext httpContext) =>
    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
{
    var payload = new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1)
        }),
        durationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
        timestampUtc = DateTime.UtcNow
    };

    return context.Response.WriteAsJsonAsync(
        payload,
        cancellationToken: context.RequestAborted);
}
