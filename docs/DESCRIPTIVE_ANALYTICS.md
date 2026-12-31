# Descriptive Analytics — Planning and Reference

Status: Phase 0 (inspection complete).

This document describes the existing data sources, reusable components, metric
definitions, access rules, and limitations for the Descriptive Analytics
feature. It is updated at the end of implementation.

## 1. Available Analytics Data Sources

| Domain | Entities / fields used | Notes |
| --- | --- | --- |
| Inventory items | `InventoryItems` (`Id`, `ItemCode`, `StockNumber`, `Name`, `CategoryId`, `UnitOfMeasureId`, `ReorderLevel`, `IsActive`) | Reference master data |
| Inventory categories | `InventoryCategories` (`Id`, `Name`) | Category distribution |
| Units of measure | `UnitsOfMeasure` (`Id`, `Code`, `Name`) | Quantities are grouped by unit where needed |
| Warehouses / locations | `Warehouses`, `StorageLocations` | Warehouse stock distribution, movement filter |
| Stock balances | `InventoryStockBalances.QuantityOnHand` | Current balance only, not historical |
| Location balances | `InventoryLocationStockBalances` (`InventoryItemId`, `StorageLocationId`, `QuantityOnHand`) | Warehouse distribution |
| Stock transactions | `InventoryStockTransactions` (`TransactionType`, `Quantity`, `QuantityBefore`, `QuantityAfter`, `ReferenceNumber`, `StorageLocationId`, `CreatedAtUtc`) | Posted StockIn / StockOut / Adjustment ledger |
| Requisitions | `Requisitions` (`DepartmentId`, `FiscalYearId`, `RequestedAtUtc`, `Status`) | Department and fiscal year scoped |
| Requisition items | `RequisitionItems` (`PPMPItemId`, `InventoryItemId`, `QuantityRequested`, `FulfilledQuantity`) | Top requested items, PPMP usage |
| Returns | `RequisitionIssuanceReturns`, `RequisitionIssuanceReturnItems` (`ReturnedAtUtc`, `QuantityReturned`) | Identifiable stock returns |
| Approvals | `RequisitionApprovals` (`StartedAtUtc`, `CompletedAtUtc`, `IsCompleted`, `IsRejected`, `IsCancelled`) | Approval turnaround |
| Fulfillment | `FulfillmentRecords` (`Status`, `RequestingDepartmentId`, `AcceptedAtUtc`, `CompletedAtUtc`), `FulfillmentItems` | Fulfillment metrics and trend |
| Delivery | `Deliveries` (`Status`, `CreatedAtUtc`, `DispatchedAtUtc`), `DeliveryItems` (`QuantityPrepared`) | Dispatch trend |
| Receiving | `DeliveryReceipts`, `DeliveryReceiptLines` (`ReceivedAtUtc`, `QuantityReceived`), `DeliveryReceivingExceptions` (`Status`, `RecordedAtUtc`) | Fully / partially received, exceptions |
| Planning | `FiscalYears`, `Ppmps` (`Status`, `FiscalYearId`, `DepartmentId`), `PpmpItems` (`ApprovedQuantity`, `PlannedQuantity`) | PPMP utilization |
| Organization | `Departments` (`Id`, `Code`, `Name`, `IsProcessingDepartment`) | Department labels and processing-department scope |

Existing analytics-like services:
- `Reporting` module (`api/reports/*`) — read-only cross-context queries.
- `FulfillmentService.GetDashboardAsync` — Fulfillment dashboard response.
- `FulfillmentDashboardInventorySource` — inventory totals and recent activity.
- `PpmpUsageProvider` / `IRequisitionRepository.GetPpmpItemUsageAsync` — existing
  PPMP reserved and fulfilled quantity rules.

## 2. Existing Components to Reuse

Backend:
- Modular Clean Architecture, `IAccessContextProvider`, `AccessContext`.
- Reporting module as the read-only cross-context query layer (already an
  approved exception to module isolation).
- Existing permission policies (`permission:<code>`).
- Existing DTO conventions (records), controller error mapping.
- Existing `Delivery`, `Fulfillment`, `Planning`, `Approvals`, `Inventory`,
  `Requisitions`, `Organization` DbContexts.

Frontend:
- `DashboardPage.tsx` route `/dashboard` and navigation entry.
- Existing Recharts usage and chart color/tooltip conventions in
  `DashboardCharts.tsx`.
- TanStack Query, `usePermissions`, `apiRequest`, existing theme CSS variables.
- Existing permission constants for inventory, requisitions, fulfillment,
  deliveries, planning.
- Existing module pages for drill-down links.

## 3. Planned Metrics and Charts

### Summary
- Stock issued (period)
- Stock received (period)
- Requisitions submitted (period)
- Fulfillment completion rate
- Low-stock items (current snapshot)

### Inventory
- Total registered items, current available quantity, low stock, out of stock
- Stock received, issued, adjusted, returned in period
- Stock movement trend (daily / weekly / monthly)
- Category distribution (item count)
- Top 10 most issued items (issued quantity)
- Stock health distribution
- Warehouse stock distribution
- Turnover indicators: null (no reliable historical balances)

### Requisitions
- Submitted, approved, rejected, pending, cancelled counts
- Approval rate
- Average approval processing hours
- Requisition volume trend
- Status distribution
- Department comparison (global users only)
- Top requested items

### Fulfillment and Delivery
- Accepted, completed records, completion rate, average processing hours
- Fulfillment trend and status distribution
- Average duration by month
- Dispatched, fully received, partially received, outstanding deliveries
- Delivery and receiving trend
- Receiving exception distribution

### PPMP
- Approved PPMP count
- Planned and utilized quantities, remaining, utilization percentage
- Utilization by fiscal year and department
- Top utilized PPMP items
- Utilization status distribution (fully / partially / not utilized)

## 4. Metric Calculation Definitions

- **Date range**: inclusive `fromUtc` to `toUtc`; defaults to the current
  fiscal year when a fiscal year covers today, otherwise the current calendar
  year. Maximum span is configurable (`Analytics:MaxRangeDays`, default 730).
- **Stock received**: sum of `StockIn` transaction quantities in the period,
  excluding seeded opening stock (`OPENING-` / `SEED-OPENING-` references) and
  internal location transfers.
- **Stock issued**: sum of `StockOut` transaction quantities in the period,
  excluding internal location transfers and returns (which post as `StockIn`).
- **Internal transfer**: a `ReferenceNumber` that appears in both a `StockOut`
  and a `StockIn` transaction with different non-null storage locations. These
  are excluded from organization-wide received/issued totals.
- **Stock adjusted**: sum of absolute changes (`|QuantityAfter - QuantityBefore|`)
  for `Adjustment` transactions in the period.
- **Stock returned**: sum of `RequisitionIssuanceReturnItems.QuantityReturned`
  for returns recorded in the period.
- **Low stock**: `0 < quantityOnHand <= reorderLevel`.
- **Out of stock**: `quantityOnHand <= 0` (including items without a balance).
- **Healthy**: `quantityOnHand > reorderLevel`.
- **Requisition submitted**: requisitions created in the period excluding
  `Draft`.
- **Approved requisitions**: current status in `Approved`, `FulfillmentInProgress`
  or `Fulfilled`. **Rejected**: `Rejected`. **Pending**: `Submitted`.
  **Cancelled**: `Cancelled`.
- **Approval rate**: `approved / (approved + rejected)`, or null when the
  denominator is zero.
- **Average approval time**: mean of `(CompletedAtUtc - StartedAtUtc)` for
  completed requisition approvals linked to requisitions in the period.
- **Fulfillment completion rate**: completed records / accepted records in the
  period cohort. Completed records are those whose status is `Completed`.
- **Average fulfillment duration**: mean of
  `(CompletedAtUtc - AcceptedAtUtc)` for completed records.
- **Delivery received status**: per dispatched delivery, compare cumulative
  `DeliveryReceiptLines.QuantityReceived` with `DeliveryItems.QuantityPrepared`.
  Full when every line reaches its prepared quantity, partial when some quantity
  is received, otherwise outstanding.
- **PPMP approved quantity**: `ApprovedQuantity` when set, otherwise
  `PlannedQuantity`.
- **PPMP utilized quantity**: existing rule from `GetPpmpItemUsageAsync`
  (`FulfilledQuantity` including status `Fulfilled` fallback, plus reserved
  outstanding quantities). Utilization % = utilized / approved * 100.
- **PPMP utilization status**: fully (utilized >= approved), partial
  (utilized > 0), not utilized (utilized == 0).
- Document counts and quantities are never combined into one metric.

## 5. Permission and Data-Scope Rules

Access scope is resolved on the server from `AccessContext`:
- `Global`: user holds `data.global.read` (System Administrator). Sees all
  authorized analytics and the department comparison chart. May filter by any
  department.
- `ProcessingDepartment`: department flagged `IsProcessingDepartment`. Sees
  centralized operational analytics (inventory, fulfillment, delivery). Its
  requisition and PPMP data is limited to its own department unless global.
- `RequestingDepartment`: any other department. Sees own requisitions,
  approvals, fulfillment, deliveries, exceptions, and PPMP utilization.
  Shared inventory aggregates follow the existing shared warehouse rules.
- Missing access context or null department without global access denies
  department-scoped data.

Section authorization reuses existing permission policies:
- Inventory analytics: `inventory.stock.read`
- Requisition analytics: `requisitions.read`
- Fulfillment analytics: `fulfillment.read`
- Delivery analytics: `deliveries.read` (fulfillment delivery also requires
  fulfillment read where applicable)
- PPMP analytics: `planning.ppmp.read`
- Summary: requires authentication and includes only permitted sections; the
  summary endpoint uses the same scope resolver and returns only sections the
  caller may read.

No new permissions are required in Phase 1; the existing identity and
navigation permission system is unchanged.

## 6. Missing Historical Fields and Limitations

- No historical stock balance snapshots. Inventory turnover and historical
  balance reconstruction are not possible. Current stock balances are labeled
  as current snapshots only.
- Requisition status is the current status, not status history. "Approved"
  counts include current approved/fulfilled/in-progress statuses.
- Opening stock is stored as `StockIn` transactions with `OPENING-` references
  and is excluded from ordinary received metrics.
- Quantities from different units of measure cannot be meaningfully summed.
  Response contracts include per-unit breakdowns where charts compare
  quantities; summary totals are labeled as mixed-unit operational totals.
- Delivery receiving timestamps are on `DeliveryReceipt` records; a delivery
  with partial receipts counts as partially received until every prepared
  quantity is received.
- PPMP utilization depends on requisition activity captured by existing
  `GetPpmpItemUsageAsync`; procurement completion is not inferred from
  requisitions alone.
- No per-department stock ownership exists; inventory analytics are shared
  warehouse aggregates.

## 7. Implementation Phase Checklist

- [x] Phase 0 — Existing system inspection and planning document
- [x] Phase 1 — Analytics backend foundation, filters, scope and contracts
- [x] Phase 2 — Inventory descriptive analytics
- [x] Phase 3 — Requisition and department analytics
- [x] Phase 4 — Fulfillment, delivery and receiving analytics
- [x] Phase 5 — PPMP and fiscal year utilization analytics
- [x] Phase 6 — Descriptive analytics dashboard replacement
- [x] Phase 7 — Integration, verification, documentation and final report

## 8. API Endpoints

All endpoints are read-only, prefixed with `/api/analytics`, and require authentication.

| Endpoint | Permission | Description |
| --- | --- | --- |
| `GET /api/analytics/summary` | authenticated | Summary cards and deterministic insights |
| `GET /api/analytics/inventory` | `inventory.stock.read` | Inventory analytics |
| `GET /api/analytics/requisitions` | `requisitions.read` | Requisition and department analytics |
| `GET /api/analytics/fulfillment` | `fulfillment.read` | Fulfillment analytics |
| `GET /api/analytics/delivery` | `deliveries.read` | Delivery and receiving analytics |
| `GET /api/analytics/ppmp` | `planning.ppmp.read` | PPMP utilization analytics |

Common query parameters: `fromUtc`, `toUtc`, `fiscalYearId`, `departmentId`, `categoryId`, `warehouseId`.

## 9. Frontend Dashboard

- Route: existing `/dashboard`, title "Inventory Analytics".
- Global filters: date range, fiscal year, department (global users), category and warehouse (inventory readers).
- Sections: executive summary, inventory activity, requisition analysis, inventory consumption, operational performance, PPMP utilization, key observations.
- Uses TanStack Query with filter-derived query keys and 60-second stale time.
- Reuses `AnalyticsCharts.tsx` primitives and `format.ts` helpers.
- Preserves the separate System Dashboard for infrastructure health.

## 10. Verification Results

- Backend build: succeeded (0 warnings, 0 errors).
- Backend unit tests: 1232 passed, 0 failed.
- Frontend lint: passed (0 errors).
- Frontend production build: succeeded.
- Frontend tests: 541 passed; 6 pre-existing route-protection failures unrelated to this change.
