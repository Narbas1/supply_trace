CREATE CONSTRAINT recall_action_change_id IF NOT EXISTS FOR (n:RecallActionChange) REQUIRE n.id IS UNIQUE;
CREATE INDEX recall_action_change_company IF NOT EXISTS FOR (n:RecallActionChange) ON (n.companyId);
// Old actions have only their current state. Preserve it as a clearly labelled baseline, never invent earlier changes.
MATCH (a:RecallAction)
WHERE NOT EXISTS { MATCH (a)-[:HAS_CHANGE]->(:RecallActionChange) }
MERGE (a)-[:HAS_CHANGE]->(h:RecallActionChange {id:'baseline:'+a.id})
ON CREATE SET h.companyId=a.companyId,h.sequence=1,h.status=a.status,h.notes=coalesce(a.notes,''),
    h.isBaseline=true,h.createdAt=coalesce(a.updatedAt,a.createdAt),a.changeSequence=1;
