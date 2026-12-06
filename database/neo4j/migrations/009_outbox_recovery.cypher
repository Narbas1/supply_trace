CREATE INDEX outbox_dead_letters IF NOT EXISTS FOR (e:OutboxEvent) ON (e.companyId,e.status,e.deadLetteredAt);
