// Preserve old single-role memberships and invitations. New writes keep role as a compatibility summary.
MATCH ()-[m:MEMBER_OF]->() WHERE m.roles IS NULL SET m.roles=[m.role];
MATCH (i:Invitation) WHERE i.roles IS NULL SET i.roles=[i.role];
MATCH (p:Partnership) WHERE p.generation IS NULL SET p.generation=1;
MATCH (l:TransferLink),(p:Partnership {id:l.partnershipId})
WHERE l.partnershipGeneration IS NULL
SET l.partnershipGeneration=p.generation;
// Revoke old consent permanently. Renewals get a new generation and require fresh links.
MATCH (l:TransferLink),(p:Partnership {id:l.partnershipId})
WHERE p.status='Revoked' AND l.status IN ['Pending','Confirmed']
SET l.status='Revoked',l.revokedAt=datetime();
DROP CONSTRAINT transfer_sender_line IF EXISTS;
DROP CONSTRAINT transfer_receiver_line IF EXISTS;
MATCH (l:TransferLink)
WHERE l.status IN ['Pending','Confirmed']
SET l.senderReservationKey=l.senderLineId,l.receiverReservationKey=l.receiverLineId;
MATCH (l:TransferLink) WHERE l.status='Revoked'
REMOVE l.senderReservationKey,l.receiverReservationKey;
CREATE CONSTRAINT transfer_sender_reservation IF NOT EXISTS FOR (n:TransferLink) REQUIRE n.senderReservationKey IS UNIQUE;
CREATE CONSTRAINT transfer_receiver_reservation IF NOT EXISTS FOR (n:TransferLink) REQUIRE n.receiverReservationKey IS UNIQUE;
CREATE CONSTRAINT quality_exposure_key IF NOT EXISTS FOR (n:QualityExposure) REQUIRE n.tenantKey IS UNIQUE;
CREATE INDEX quality_exposure_batch IF NOT EXISTS FOR (n:QualityExposure) ON (n.companyId,n.batchId);
