namespace SupplyTrace.Api.Dtos;

// Response models describe the public JSON shape. Neo4j storage properties are removed by PublicDictionaryConverter.
public record PageResponse<T>(IReadOnlyList<T> Items,long TotalCount,int Page,int PageSize);
public record IdStatusResponse(Guid Id,string Status);
public record ChangedResponse(Guid Id,bool Changed);
public record UserResponse(Guid Id,string Email,string Name);
public record TokenResponse(string AccessToken,string TokenType,DateTimeOffset ExpiresAt);
public record CompanySummaryResponse(Guid Id,string Name,string? Email,string Role,IReadOnlyList<string> Roles);
public record ProfileResponse(Guid Id,string Email,string Name,IReadOnlyList<CompanySummaryResponse> Companies);
public record MembershipResponse(Guid CompanyId,string Role,IReadOnlyList<string> Roles);
public record MemberResponse(Guid Id,string Name,string Email,string Role,IReadOnlyList<string> Roles,bool Active);
public record InvitationResponse(Guid Id,string Email,string Role,IReadOnlyList<string> Roles,string Status,DateTimeOffset ExpiresAt,string? Token);
public record NotificationResponse(Guid Id,Guid CompanyId,string Kind,string Message,Guid EntityId,DateTimeOffset CreatedAt,bool Read);
public record AuditResponse(Guid Id,Guid CompanyId,Guid ActorUserId,Guid EntityId,string Action,DateTimeOffset CreatedAt);
public record PartnershipResponse(Guid Id,Guid SenderCompanyId,Guid ReceiverCompanyId,string Status,int Generation,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt);
public record SharedTransferResponse(Guid Id,Guid PartnershipId,Guid SenderCompanyId,Guid ReceiverCompanyId,string BatchCode,
    string Unit,string Status,decimal Quantity,DateTimeOffset CreatedAt,DateTimeOffset? ConfirmedAt);
public class EntityResponse
{
    public Guid Id {get;init;}
    public Guid CompanyId {get;init;}
    public DateTimeOffset? CreatedAt {get;init;}
    public DateTimeOffset? UpdatedAt {get;init;}
}
public class CompanyResponse : EntityResponse
{
    public string Name {get;init;}="";public string Email {get;init;}="";
    public string? RegistrationCode {get;init;} public string? Phone {get;init;} public string? Description {get;init;}
}
public class WarehouseResponse : EntityResponse
{
    public string Name {get;init;}="";public string Address {get;init;}="";public string Status {get;init;}="";
}
public class ProductResponse : EntityResponse
{
    public string Sku {get;init;}="";public string Name {get;init;}="";public string ProductType {get;init;}="";
    public string Unit {get;init;}="";public string Status {get;init;}="";public string? Category {get;init;}public string? Description {get;init;}
}
public class PartnerResponse : EntityResponse
{
    public string Name {get;init;}="";public string PartnerType {get;init;}="";public string Status {get;init;}="";
    public string? Email {get;init;}public string? Address {get;init;}public string? Phone {get;init;}public string? RegistrationCode {get;init;}
}
public class QuantityResponse : EntityResponse
{
    public decimal Quantity {get;init;}public string Unit {get;init;}="";
}
public class DocumentResponse : EntityResponse {public string Status {get;init;}="";}
public record ReceiptLineResponse(Guid Id,Guid ProductId,Guid? BatchId,string BatchCode,string SourceBatchCode,decimal Quantity,string Unit,int LineNumber);
public class ReceiptResponse : DocumentResponse
{
    public Guid WarehouseId {get;init;} public Guid SupplierId {get;init;} public DateTimeOffset ReceivedAt {get;init;}
    public DateTimeOffset? ConfirmedAt {get;init;}public string? Notes {get;init;}public IReadOnlyList<ReceiptLineResponse>? Lines {get;init;}
}
public class BalanceResponse
{
    public Guid CompanyId {get;init;} public Guid WarehouseId {get;init;}public Guid BatchId {get;init;} public Guid ProductId {get;init;}
    public decimal AvailableQuantity {get;init;}public decimal BlockedQuantity {get;init;}public string Unit {get;init;}="";public DateTimeOffset? UpdatedAt {get;init;}
}
public class BatchResponse : EntityResponse
{
    public Guid ProductId {get;init;}public string BatchCode {get;init;}="";public string? SourceBatchCode {get;init;}
    public decimal QuantityCreated {get;init;}public string Unit {get;init;}="";public string QualityStatus {get;init;}="";
    public IReadOnlyList<BalanceResponse>? Balances {get;init;}
}
public class MovementResponse : QuantityResponse
{
    public Guid WarehouseId {get;init;}public Guid BatchId {get;init;}public Guid ProductId {get;init;}
    public Guid? DocumentId {get;init;}public Guid? ReceiptId {get;init;}public string Type {get;init;}="";
    public decimal? BlockedChange {get;init;}public Guid ActorUserId {get;init;}
}
public record BomLineResponse(Guid ProductId,decimal Quantity,string Unit,int LineNumber);
public class BomResponse : EntityResponse
{
    public Guid ProductId {get;init;}public int Version {get;init;}public string Unit {get;init;}="";public IReadOnlyList<BomLineResponse>? Lines {get;init;}
}
public record ConsumptionResponse(Guid BatchId,Guid ProductId,Guid WarehouseId,decimal Quantity,string Unit);
public class ProductionResponse : DocumentResponse
{
    public Guid ProductId {get;init;}public Guid BomVersionId {get;init;}public decimal Quantity {get;init;}public string Unit {get;init;}="";
    public Guid? OutputBatchId {get;init;}public Guid? DestinationWarehouseId {get;init;}public DateTimeOffset? CompletedAt {get;init;}
    public IReadOnlyList<ConsumptionResponse>? Consumptions {get;init;}
}
public record ShipmentLineResponse(Guid Id,Guid BatchId,Guid ProductId,decimal Quantity,string Unit,int LineNumber);
public class ShipmentResponse : DocumentResponse
{
    public Guid WarehouseId {get;init;}public Guid RecipientId {get;init;}public string RecipientName {get;init;}="";
    public DateTimeOffset? DispatchedAt {get;init;}public DateTimeOffset? DeliveredAt {get;init;}public IReadOnlyList<ShipmentLineResponse>? Lines {get;init;}
}
public class IncidentResponse : DocumentResponse
{
    public Guid BatchId {get;init;}public string Reason {get;init;}="";public string? CloseNotes {get;init;}
}
public class TransferResponse : DocumentResponse
{
    public Guid SourceWarehouseId {get;init;}public Guid DestinationWarehouseId {get;init;}public Guid BatchId {get;init;}
    public decimal Quantity {get;init;}public string Unit {get;init;}="";
}
public record AffectedBatchResponse(Guid Id,string BatchCode,Guid ProductId,string Unit,decimal PotentiallyImpactedQuantity,bool IsSnapshot);
public record RecallChangeResponse(Guid Id,int Sequence,string? PreviousStatus,string Status,string? PreviousNotes,string Notes,
    Guid? ActorUserId,DateTimeOffset CreatedAt,bool IsBaseline);
public class RecallActionResponse : DocumentResponse
{
    public string Type {get;init;}="";public string Notes {get;init;}="";public IReadOnlyList<RecallChangeResponse> History {get;init;}=[];
}
public class RecallResponse : DocumentResponse
{
    public Guid BatchId {get;init;}public string Reason {get;init;}="";public DateTimeOffset? ResolvedAt {get;init;}
    public IReadOnlyList<AffectedBatchResponse>? AffectedBatches {get;init;}public IReadOnlyList<RecallActionResponse>? Actions {get;init;}
}
public record CacheResponse(string Status);
public record TraceBatchResponse(Guid Id,string BatchCode,Guid ProductId,string Unit,string QualityStatus,decimal PotentiallyImpactedQuantity);
public record GraphEdgeResponse(Guid Source,Guid Target,string Type);
public record GraphResponse(IReadOnlyList<TraceBatchResponse> Nodes,IReadOnlyList<GraphEdgeResponse> Edges);
public record ImpactInventoryResponse(Guid WarehouseId,string WarehouseName,Guid BatchId,string Unit,decimal AvailableQuantity,decimal BlockedQuantity);
public record ImpactShipmentResponse(Guid ShipmentId,Guid BatchId,decimal Quantity,string Unit,string Status,Guid RecipientId,string RecipientName);
public record TraceResponse(Guid RootBatchId,TraceBatchResponse RootBatch,string Scope,bool IsPotentialImpact,string Direction,bool Truncated,
    int MaxDepth,int MaxNodes,IReadOnlyList<TraceBatchResponse> ImpactedBatches,IReadOnlyList<ImpactInventoryResponse> Inventory,
    IReadOnlyList<ImpactShipmentResponse> Shipments,GraphResponse Graph,CacheResponse Cache);
public record DashboardResponse(long Warehouses,long Batches,long DraftProduction,long DispatchedShipments,long OpenIncidents,CacheResponse Cache);
public record BlockResponse(Guid RootBatchId,IReadOnlyList<Guid> AffectedBatchIds,int BlockedBalances);
public record BatchStatusResponse(Guid BatchId,string QualityStatus);
public record DeadLetterResponse(Guid Id,Guid CompanyId,Guid EntityId,string EventType,string Status,int Attempts,string LastError,
    DateTimeOffset OccurredAt,DateTimeOffset DeadLetteredAt);
public record OverviewRow(string Event_type,long Events);
public record ReceiptRow(string Day,Guid Product_id,string Unit,decimal Quantity);
public record ProductionRow(string Day,Guid Product_id,string Unit,long Orders,decimal Quantity);
public record ShipmentRow(string Day,string Event_type,long Shipments);
public record QualityRow(string Day,string Supplier_id,string Product_id,string Event_type,long Events);
public record DurationRow(string Entity_id,long Duration_seconds,decimal Average_duration_seconds);
public record AnalyticsDashboardRow(long CompaniesRegistered,long WarehousesCreated,long ProductsCreated,long Receipts,long ProductionOrders,
    long ShipmentsDispatched,long ShipmentsDelivered,long QualityIncidents,long ImpactAnalyses,long RecallsStarted,long RecallsResolved);
public record AnalyticsResponse<T>(string Report,DateTimeOffset From,DateTimeOffset To,Guid CompanyId,string Granularity,Guid? ProductId,
    Guid? SupplierId,string? EventType,bool IncludeSynthetic,IReadOnlyList<T> Items,int Limit,bool Truncated,bool IsEventuallyConsistent);
