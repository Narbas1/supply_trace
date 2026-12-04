CREATE CONSTRAINT goods_receipt_id IF NOT EXISTS
FOR (r:GoodsReceipt) REQUIRE r.id IS UNIQUE;
CREATE CONSTRAINT goods_receipt_line_id IF NOT EXISTS
FOR (l:GoodsReceiptLine) REQUIRE l.id IS UNIQUE;
CREATE CONSTRAINT batch_id IF NOT EXISTS
FOR (b:Batch) REQUIRE b.id IS UNIQUE;
CREATE CONSTRAINT batch_tenant_key IF NOT EXISTS
FOR (b:Batch) REQUIRE b.tenantKey IS UNIQUE;
CREATE CONSTRAINT stock_balance_key IF NOT EXISTS
FOR (s:StockBalance) REQUIRE s.tenantKey IS UNIQUE;
CREATE CONSTRAINT stock_movement_id IF NOT EXISTS
FOR (m:StockMovement) REQUIRE m.id IS UNIQUE;
CREATE CONSTRAINT audit_entry_id IF NOT EXISTS
FOR (a:AuditEntry) REQUIRE a.id IS UNIQUE;
CREATE CONSTRAINT outbox_event_id IF NOT EXISTS
FOR (e:OutboxEvent) REQUIRE e.id IS UNIQUE;
CREATE INDEX receipt_company_status IF NOT EXISTS
FOR (r:GoodsReceipt) ON (r.companyId, r.status);
CREATE INDEX batch_company_product IF NOT EXISTS
FOR (b:Batch) ON (b.companyId, b.productId);
CREATE INDEX balance_company_warehouse IF NOT EXISTS
FOR (s:StockBalance) ON (s.companyId, s.warehouseId);
CREATE INDEX movement_company_time IF NOT EXISTS
FOR (m:StockMovement) ON (m.companyId, m.createdAt);
