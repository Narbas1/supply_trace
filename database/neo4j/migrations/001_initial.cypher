// Initial Company and Warehouse schema.
// IF NOT EXISTS makes this migration safe to run repeatedly.

CREATE CONSTRAINT company_id IF NOT EXISTS
FOR (company:Company) REQUIRE company.id IS UNIQUE;

CREATE CONSTRAINT warehouse_id IF NOT EXISTS
FOR (warehouse:Warehouse) REQUIRE warehouse.id IS UNIQUE;

CREATE INDEX warehouse_company_id IF NOT EXISTS
FOR (warehouse:Warehouse) ON (warehouse.companyId);

// Ownership model: (Company)-[:HAS_WAREHOUSE]->(Warehouse).
// Create the warehouse and its ownership relationship in one application
// transaction. The application must enforce that warehouse.companyId equals
// company.id and that each warehouse belongs to exactly one company.
// This migration creates schema only; it does not create business data.
