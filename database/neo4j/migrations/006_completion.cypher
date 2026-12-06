CREATE CONSTRAINT invitation_id IF NOT EXISTS FOR (n:Invitation) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT invitation_key IF NOT EXISTS FOR (n:Invitation) REQUIRE n.tenantKey IS UNIQUE;
CREATE CONSTRAINT invitation_token IF NOT EXISTS FOR (n:Invitation) REQUIRE n.tokenHash IS UNIQUE;
CREATE CONSTRAINT stock_transfer_id IF NOT EXISTS FOR (n:StockTransfer) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT recall_id IF NOT EXISTS FOR (n:RecallCase) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT recall_action_id IF NOT EXISTS FOR (n:RecallAction) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT partnership_id IF NOT EXISTS FOR (n:Partnership) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT partnership_key IF NOT EXISTS FOR (n:Partnership) REQUIRE n.pairKey IS UNIQUE;
CREATE CONSTRAINT transfer_link_id IF NOT EXISTS FOR (n:TransferLink) REQUIRE n.id IS UNIQUE;
// Active line reservations are managed by 008; revoked links retain their historical line IDs.
CREATE CONSTRAINT notification_id IF NOT EXISTS FOR (n:Notification) REQUIRE n.id IS UNIQUE;
CREATE CONSTRAINT notification_read_key IF NOT EXISTS FOR (n:NotificationRead) REQUIRE n.tenantKey IS UNIQUE;
CREATE INDEX notification_company IF NOT EXISTS FOR (n:Notification) ON (n.companyId, n.createdAt);
CREATE INDEX outbox_status IF NOT EXISTS FOR (n:OutboxEvent) ON (n.status, n.nextAttemptAt);
CREATE INDEX recall_company IF NOT EXISTS FOR (n:RecallCase) ON (n.companyId, n.status);
CREATE INDEX transfer_company IF NOT EXISTS FOR (n:StockTransfer) ON (n.companyId, n.status);
CREATE CONSTRAINT notification_dedup IF NOT EXISTS FOR (n:Notification) REQUIRE n.dedupKey IS UNIQUE;
