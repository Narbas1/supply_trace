import { useState } from "react";
import { useSession } from "../auth/Session";
import { ErrorBanner, Loading, Modal } from "../components/UI";
import {
  Heading,
  Lookup,
  RecordView,
  EntityForm,
  Table,
  Pager,
} from "../components/Workspace";
import { can, records, text, translations, type Entity } from "../lib/model";
import type { Company } from "../types";
import { message } from "../api/client";
interface Trace {
  rootBatch: Entity;
  rootBatchId: string;
  truncated: boolean;
  direction: string;
  cache: { status: string };
  graph: { nodes: Entity[]; edges: { source: string; target: string }[] };
  inventory: Entity[];
  shipments: Entity[];
  impactedBatches: Entity[];
}
export function TracePage({ company }: { company: Company }) {
  const { request } = useSession();
  const [batch, setBatch] = useState("");
  const [direction, setDirection] = useState("impact");
  const [depth, setDepth] = useState(10);
  const [maxNodes, setMaxNodes] = useState(300);
  const [data, setData] = useState<Trace | null>(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);
  const [blocking, setBlocking] = useState(false);
  const [busy, setBusy] = useState(false);
  const [page, setPage] = useState(1);
  const c = `/companies/${company.id}`;
  async function analyse() {
    setError("");
    setLoading(true);
    setData(null);
    try {
      setData(
        await request<Trace>(
          `${c}/batches/${batch}/${direction}?maxDepth=${depth}&maxNodes=${maxNodes}`,
        ),
      );
      setPage(1);
    } catch (e) {
      setError(message(e));
    } finally {
      setLoading(false);
    }
  }
  return (
    <>
      <Heading
        title="Atsekamumas"
        description="Sekite partijos kilmę arba įvertinkite jos galimą poveikį gaminiams, sandėliams ir gavėjams."
      />
      <section className="panel settings-panel">
        <div className="trace-controls">
          <label>
            Partija
            <Lookup
              source={`${c}/batches`}
              label="Analizės partija"
              value={batch}
              disabled={loading}
              onChange={(v) => {
                setBatch(v);
                setData(null);
              }}
            />
          </label>
          <label>
            Kryptis
            <select
              value={direction}
              disabled={loading}
              onChange={(e) => {
                setDirection(e.target.value);
                setData(null);
              }}
            >
              <option value="impact">Poveikis: įvestis → gaminiai</option>
              <option value="upstream">Kilmė: gaminys → įvestys</option>
            </select>
          </label>
          <label>
            Gylis
            <input
              type="number"
              min="1"
              max="10"
              value={depth}
              disabled={loading}
              onChange={(e) => {
                setDepth(Number(e.target.value));
                setData(null);
              }}
            />
          </label>
          <label>
            Mazgų riba
            <input
              type="number"
              min="1"
              max="1000"
              value={maxNodes}
              disabled={loading}
              onChange={(e) => {
                setMaxNodes(Number(e.target.value));
                setData(null);
              }}
            />
          </label>
        </div>
        <button
          className="button primary"
          disabled={
            !batch ||
            loading ||
            depth < 1 ||
            depth > 10 ||
            maxNodes < 1 ||
            maxNodes > 1000
          }
          onClick={analyse}
        >
          Analizuoti partiją
        </button>
      </section>
      <ErrorBanner>{error}</ErrorBanner>
      {loading && <Loading />}
      {data && (
        <>
          {data.truncated && (
            <div className="warning-banner" role="alert">
              Rezultatas nepilnas: pasiekta grafo riba. Padidinkite ribas; šių
              duomenų nepakanka visam poveikiui nustatyti.
            </div>
          )}
          <div className="section-title">
            <h2>
              {data.direction === "Upstream"
                ? "Kilmės grafas"
                : "Galimo poveikio grafas"}
            </h2>
            <span>
              {data.graph.nodes.length} partijų · cache {data.cache?.status}
            </span>
          </div>
          <p className="form-help">
            Rodyklė eina nuo sunaudotos įvesties į pagamintą partiją. Tai
            potencialus visos partijos poveikis, ne tikslios brokuotų vienetų
            dalies skaičiavimas.
          </p>
          <Graph graph={data.graph} root={data.rootBatchId} />
          <section className="panel settings-panel">
            <h2>Pradinė partija</h2>
            <RecordView record={data.rootBatch} />
            {can(company, "QualityManager") && direction === "impact" && (
              <button
                className="button danger"
                disabled={data.truncated}
                onClick={() => setBlocking(true)}
              >
                Blokuoti partijos poveikį
              </button>
            )}
          </section>
          <section className="panel">
            <div className="panel-title">
              <h2>Susijusios partijos</h2>
            </div>
            <Table
              items={data.impactedBatches.slice((page - 1) * 10, page * 10)}
              columns={[
                "batchCode",
                "productId",
                "qualityStatus",
                "potentiallyImpactedQuantity",
                "unit",
              ]}
            />
            <Pager
              page={page}
              total={data.impactedBatches.length}
              onPage={setPage}
            />
          </section>
          <section className="panel">
            <div className="panel-title">
              <h2>Susiję likučiai</h2>
            </div>
            <Table
              items={data.inventory}
              columns={[
                "warehouseName",
                "batchId",
                "availableQuantity",
                "blockedQuantity",
                "unit",
              ]}
            />
          </section>
          <section className="panel">
            <div className="panel-title">
              <h2>Siuntos ir gavėjai</h2>
            </div>
            <Table
              items={data.shipments}
              columns={[
                "shipmentId",
                "recipientName",
                "batchId",
                "quantity",
                "unit",
                "status",
              ]}
            />
          </section>
        </>
      )}
      {blocking && (
        <Modal
          title="Blokuoti paveiktas atsargas"
          busy={busy}
          onClose={() => setBlocking(false)}
        >
          <EntityForm
            fields={[]}
            hint="Serveris iš naujo apskaičiuos poveikį ir užblokuos prieinamas įmonės partijų atsargas. Tai neleis jų naudoti gamyboje ar išsiųsti. Partnerių atsargos automatiškai neblokuojamos."
            submitLabel="Blokuoti atsargas"
            onCancel={() => setBlocking(false)}
            onSubmit={async () => {
              setBusy(true);
              try {
                await request(`${c}/batches/${batch}/block-impact`, {
                  method: "POST",
                });
                setBlocking(false);
                await analyse();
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
function Graph({ graph, root }: { graph: Trace["graph"]; root: string }) {
  const nodes = graph.nodes.slice(0, 100);
  const included = new Set(nodes.map((n) => text(n.id)));
  const edges = graph.edges.filter(
    (e) => included.has(e.source) && included.has(e.target),
  );
  // Backend edges point output -> input; display the product flow input -> output.
  const level = new Map(nodes.map((n) => [text(n.id), 0]));
  for (let pass = 0; pass < Math.min(nodes.length, 12); pass++) {
    let changed = false;
    for (const e of edges) {
      const next = Math.min(12, (level.get(e.target) || 0) + 1);
      if (next > (level.get(e.source) || 0)) {
        level.set(e.source, next);
        changed = true;
      }
    }
    if (!changed) break;
  }
  const groups = new Map<number, Entity[]>();
  for (const n of nodes) {
    const l = level.get(text(n.id)) || 0;
    groups.set(l, [...(groups.get(l) || []), n]);
  }
  const width = (Math.max(0, ...groups.keys()) + 1) * 230 + 40;
  const height =
    Math.max(1, ...[...groups.values()].map((g) => g.length)) * 100 + 40;
  const positions = new Map<string, { x: number; y: number }>();
  for (const [l, group] of groups)
    group.forEach((n, i) =>
      positions.set(text(n.id), { x: 20 + l * 230, y: 20 + i * 100 }),
    );
  return (
    <section className="panel graph-panel">
      {graph.nodes.length > 100 && (
        <p className="warning-banner">
          Grafe rodoma pirmų 100 partijų; pilnas užklausos rezultatas pateiktas
          lentelėse.
        </p>
      )}
      <div
        className="graph-scroll"
        role="region"
        aria-label="Partijų kilmės grafas"
        tabIndex={0}
      >
        <svg
          width={width}
          height={height}
          role="img"
          aria-label="Partijų ryšiai nuo įvesties iki gaminio"
        >
          <defs>
            <marker
              id="arrowhead"
              markerWidth="8"
              markerHeight="8"
              refX="7"
              refY="4"
              orient="auto"
            >
              <path d="M0 0 L8 4 L0 8" fill="#8fa486" />
            </marker>
          </defs>
          {edges.map((e, i) => {
            const a = positions.get(e.target)!;
            const b = positions.get(e.source)!;
            return (
              <path
                key={i}
                d={`M${a.x + 190} ${a.y + 35} C${a.x + 212} ${a.y + 35} ${b.x - 22} ${b.y + 35} ${b.x} ${b.y + 35}`}
                fill="none"
                stroke="#9db294"
                strokeWidth="1.5"
                markerEnd="url(#arrowhead)"
              />
            );
          })}
          {nodes.map((n) => {
            const p = positions.get(text(n.id))!;
            return (
              <g key={text(n.id)} transform={`translate(${p.x},${p.y})`}>
                <title>
                  {text(n.batchCode)} · {text(n.id)} ·{" "}
                  {translations[text(n.qualityStatus)] || text(n.qualityStatus)}
                </title>
                <rect
                  width="190"
                  height="70"
                  rx="10"
                  fill={n.id === root ? "#e7f2dd" : "#f8faf5"}
                  stroke={
                    n.qualityStatus === "Approved" ? "#bfd0b6" : "#c77d65"
                  }
                  strokeWidth={n.id === root ? 2 : 1}
                />
                <text
                  x="14"
                  y="28"
                  fill="#294633"
                  fontSize="12"
                  fontWeight="600"
                >
                  {text(n.batchCode).slice(0, 23)}
                </text>
                <text x="14" y="49" fill="#7b8d72" fontSize="10">
                  {translations[text(n.qualityStatus)] || text(n.qualityStatus)}{" "}
                  · {text(n.unit)}
                </text>
              </g>
            );
          })}
        </svg>
      </div>
    </section>
  );
}
