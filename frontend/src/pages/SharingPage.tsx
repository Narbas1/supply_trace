import { useState } from "react";
import { useSession } from "../auth/Session";
import { ErrorBanner, Modal } from "../components/UI";
import { EntityForm, Heading, RecordView } from "../components/Workspace";
import { can, text, type Entity } from "../lib/model";
import type { Company } from "../types";
export function SharingPage({ company }: { company: Company }) {
  const { request } = useSession();
  const [result, setResult] = useState<Entity | null>(null);
  const [creating, setCreating] = useState(false);
  const [busy, setBusy] = useState(false);
  const c = `/companies/${company.id}`;
  return (
    <>
      <Heading
        title="Bendrinami perdavimo ryšiai"
        description="Susiekite savo siuntos eilutę su partnerio gavimo eilute arba peržiūrėkite ryšį pagal jo ID."
      />
      <div className="sharing-grid">
        <section className="panel settings-panel">
          <h2>Rasti ryšį</h2>
          <EntityForm
            fields={[{ key: "linkId", label: "Ryšio ID" }]}
            onCancel={() => setResult(null)}
            submitLabel="Peržiūrėti ryšį"
            onSubmit={async (v) => {
              setResult(
                await request<Entity>(
                  `${c}/transfers/links/${encodeURIComponent(text(v.linkId).trim())}`,
                ),
              );
            }}
          />
        </section>
        <section className="panel settings-panel">
          <h2>Naujas partnerio ryšys</h2>
          <p>
            Reikia aktyvios partnerystės ir abiejų pusių sutikimo. Gavėjas
            patvirtina pasiūlytą ryšį.
          </p>
          <p>
            Gavėjo patvirtinto priėmimo eilutės ID gaukite tiesiogiai iš
            partnerio. Eilutės kiekis, vienetas ir tiekėjo partijos kodas turi
            atitikti jūsų siuntą.
          </p>
          {can(company) && (
            <button
              className="button primary"
              onClick={() => setCreating(true)}
            >
              Pasiūlyti perdavimo ryšį
            </button>
          )}
        </section>
      </div>
      {result && (
        <section className="panel settings-panel">
          <h2>Perdavimo ryšys</h2>
          <RecordView record={result} />
          {can(company) &&
            result.status === "Pending" &&
            result.receiverCompanyId === company.id && (
              <EntityForm
                fields={[]}
                hint="Patvirtinimas suteikia sutikimą dalintis tik šiame ryšyje nurodytais atsekamumo duomenimis."
                submitLabel="Patvirtinti ryšį"
                onCancel={() => setResult(null)}
                onSubmit={async () => {
                  setResult(
                    await request<Entity>(
                      `${c}/transfers/links/${text(result.id)}/approve`,
                      { method: "POST" },
                    ),
                  );
                }}
              />
            )}
        </section>
      )}
      {creating && (
        <Modal
          title="Pasiūlyti perdavimo ryšį"
          busy={busy}
          onClose={() => setCreating(false)}
        >
          <EntityForm
            fields={[
              {
                key: "partnershipId",
                label: "Partnerystė",
                source: `${c}/partners`,
              },
              {
                key: "shipmentId",
                label: "Jūsų siunta",
                source: `${c}/shipments`,
                filter: (r) =>
                  r.status === "Dispatched" || r.status === "Delivered",
              },
              {
                key: "shipmentLineId",
                label: "Jūsų siuntos eilutė",
                source: (v) =>
                  v.shipmentId ? `${c}/shipments/${text(v.shipmentId)}` : "",
              },
              { key: "receiptLineId", label: "Partnerio priėmimo eilutės ID" },
            ]}
            submitLabel="Pasiūlyti ryšį"
            onCancel={() => setCreating(false)}
            onSubmit={async (v) => {
              setBusy(true);
              try {
                const created = await request<Entity>(`${c}/transfers/links`, {
                  method: "POST",
                  body: JSON.stringify(v),
                });
                setResult(
                  await request<Entity>(
                    `${c}/transfers/links/${text(created.id)}`,
                  ),
                );
                setCreating(false);
              } finally {
                setBusy(false);
              }
            }}
          />
        </Modal>
      )}
    </>
  );
}
export function InvitationDialog({
  onClose,
  onAccepted,
}: {
  onClose: () => void;
  onAccepted: () => void;
}) {
  const { request, reload } = useSession();
  const [busy, setBusy] = useState(false);
  const [accepted, setAccepted] = useState(false);
  return (
    <Modal title="Priimti kvietimą" busy={busy} onClose={onClose}>
      {accepted ? (
        <>
          <p className="success-banner" role="status">
            Kvietimas priimtas. Įmonė jau pridėta prie jūsų darbo erdvės.
          </p>
          <button
            className="button primary"
            onClick={() => {
              onAccepted();
              onClose();
            }}
          >
            Tęsti
          </button>
        </>
      ) : (
        <EntityForm
          fields={[
            {
              key: "token",
              label: "Kvietimo kodas",
              max: 128,
              hint: "Įveskite administratoriaus perduotą kodą. Paskyros el. paštas turi sutapti su kvietimu.",
            },
          ]}
          submitLabel="Priimti kvietimą"
          onCancel={onClose}
          onSubmit={async (v) => {
            setBusy(true);
            try {
              await request(
                `/invitations/${encodeURIComponent(text(v.token).trim())}/accept`,
                { method: "POST" },
              );
              await reload();
              setAccepted(true);
            } finally {
              setBusy(false);
            }
          }}
        />
      )}
    </Modal>
  );
}
