using Organization.Application.DTOs.Employees;

namespace Organization.Application.Services.Employees;

internal static class EmployeeImageValidator
{
    public const long MaxImageBytes = EmployeeImageLimits.MaxBytes;

    public const string JpegContentType = "image/jpeg";
    public const string PngContentType = "image/png";
    public const string WebPContentType = "image/webp";

    private static readonly string[] AllowedContentTypes =
    [
        JpegContentType,
        PngContentType,
        WebPContentType
    ];

    public static ValidatedEmployeeImage? Validate(
        EmployeeImageUpload? upload,
        string label)
    {
        if (upload is null)
            return null;

        if (upload.Content is null || upload.Content.Length == 0)
            throw new ArgumentException($"{label} file is empty.");

        if (upload.Content.Length > MaxImageBytes)
            throw new ArgumentException(
                $"{label} must not exceed 2 MB.");

        var declaredContentType = upload.ContentType?.Trim() ?? string.Empty;

        if (declaredContentType.Length > 0 &&
            !AllowedContentTypes.Contains(
                declaredContentType,
                StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"{label} must be a JPEG, PNG, or WebP image.");
        }

        var detectedContentType = DetectContentType(upload.Content);

        if (detectedContentType is null)
        {
            throw new ArgumentException(
                $"{label} must be a JPEG, PNG, or WebP image.");
        }

        return new ValidatedEmployeeImage(
            upload.Content,
            detectedContentType);
    }

    private static string? DetectContentType(byte[] content)
    {
        if (content.Length >= 3 &&
            content[0] == 0xFF &&
            content[1] == 0xD8 &&
            content[2] == 0xFF)
        {
            return JpegContentType;
        }

        if (content.Length >= 8 &&
            content[0] == 0x89 &&
            content[1] == 0x50 &&
            content[2] == 0x4E &&
            content[3] == 0x47 &&
            content[4] == 0x0D &&
            content[5] == 0x0A &&
            content[6] == 0x1A &&
            content[7] == 0x0A)
        {
            return PngContentType;
        }

        if (content.Length >= 12 &&
            content[0] == 0x52 &&
            content[1] == 0x49 &&
            content[2] == 0x46 &&
            content[3] == 0x46 &&
            content[8] == 0x57 &&
            content[9] == 0x45 &&
            content[10] == 0x42 &&
            content[11] == 0x50)
        {
            return WebPContentType;
        }

        return null;
    }
}

internal sealed record ValidatedEmployeeImage(
    byte[] Content,
    string ContentType);
