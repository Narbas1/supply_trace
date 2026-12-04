CREATE CONSTRAINT product_id IF NOT EXISTS
FOR (p:Product) REQUIRE p.id IS UNIQUE;

CREATE CONSTRAINT product_tenant_key IF NOT EXISTS
FOR (p:Product) REQUIRE p.tenantKey IS UNIQUE;

CREATE INDEX product_company_status IF NOT EXISTS
FOR (p:Product) ON (p.companyId, p.status);

CREATE CONSTRAINT external_partner_id IF NOT EXISTS
FOR (p:ExternalPartner) REQUIRE p.id IS UNIQUE;

CREATE INDEX external_partner_company_type IF NOT EXISTS
FOR (p:ExternalPartner) ON (p.companyId, p.partnerType);
