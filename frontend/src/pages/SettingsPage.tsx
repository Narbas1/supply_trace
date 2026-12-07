import { useState } from "react";
import { useSession } from "../auth/Session";
import {
  DataState,
  EntityForm,
  Heading,
  RecordView,
  useData,
} from "../components/Workspace";
import { can, type Entity } from "../lib/model";
import type { Company } from "../types";
export function SettingsPage({ company }: { company: Company }) {
  const { request, reload } = useSession();
  const [revision, setRevision] = useState(0);
  const [editing, setEditing] = useState(false);
  const path = `/companies/${company.id}`;
  const state = useData<Entity>(path, revision);
  return (
    <>
      <Heading
        title="Įmonės nustatymai"
        description="Įmonės kontaktai ir identifikatorius, kuriuo galite pasidalinti su partneriu."
      />
      <section className="panel settings-panel">
        <DataState loading={state.loading} error={state.error}>
          {state.data &&
            (editing ? (
              <EntityForm
                fields={[
                  { key: "name", label: "Pavadinimas", max: 200 },
                  {
                    key: "email",
                    label: "Kontaktinis el. paštas",
                    type: "email",
                    max: 254,
                  },
                  {
                    key: "registrationCode",
                    label: "Registracijos kodas",
                    max: 50,
                    optional: true,
                  },
                  { key: "phone", label: "Telefonas", max: 50, optional: true },
                  {
                    key: "description",
                    label: "Veiklos aprašymas",
                    type: "textarea",
                    optional: true,
                  },
                ]}
                initial={state.data}
                onCancel={() => setEditing(false)}
                onSubmit={async (value) => {
                  await request(path, {
                    method: "PUT",
                    body: JSON.stringify(value),
                  });
                  await reload();
                  setEditing(false);
                  setRevision((r) => r + 1);
                }}
              />
            ) : (
              <>
                <RecordView record={state.data} />
                <label>
                  Įmonės ID partneriams
                  <input
                    readOnly
                    value={company.id}
                    onFocus={(e) => e.target.select()}
                  />
                </label>
                {can(company) && (
                  <button
                    className="button primary"
                    onClick={() => setEditing(true)}
                  >
                    Redaguoti įmonę
                  </button>
                )}
              </>
            ))}
        </DataState>
      </section>
    </>
  );
}
