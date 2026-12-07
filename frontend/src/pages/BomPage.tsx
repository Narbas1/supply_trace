import { useState } from "react";
import { Heading, Lookup } from "../components/Workspace";
import { OperationsPage } from "./OperationsPage";
import { can } from "../lib/model";
import type { Company } from "../types";
export function BomPage({ company }: { company: Company }) {
  const [product, setProduct] = useState("");
  const c = `/companies/${company.id}`;
  return (
    <>
      <Heading
        title="Gamybos specifikacijos"
        description="BOM apibrėžia komponentų kiekius vienam produkcijos vienetui. Versijos nekintamos."
      />
      <section className="panel picker-panel">
        <label>
          Gaminys
          <Lookup
            label="BOM gaminys"
            source={`${c}/products?status=Active`}
            value={product}
            onChange={setProduct}
            filter={(r) => r.productType !== "RawMaterial"}
          />
        </label>
      </section>
      {product && (
        <OperationsPage
          key={product}
          company={company}
          resource="bom"
          override={{
            title: "BOM versijos",
            description: "Pasirinkto produkto specifikacijų istorija.",
            path: `${c}/products/${product}/bom-versions`,
            columns: ["version", "unit", "createdAt"],
            detail: true,
            ...(can(company, "ProductionWorker")
              ? {
                  createLabel: "Nauja BOM versija",
                  fields: [],
                  hint: "Nurodykite kiekius vienam gaminio vienetui. Negalima įtraukti paties gaminio ar kartoti to paties komponento.",
                  lines: {
                    key: "components",
                    title: "Komponentai",
                    fields: [
                      {
                        key: "productId",
                        label: "Komponentas",
                        source: `${c}/products?status=Active`,
                        filter: (r) => r.id !== product,
                      },
                      {
                        key: "quantity",
                        label: "Kiekis vienam gaminiui",
                        type: "number",
                      },
                    ],
                  },
                }
              : {}),
          }}
        />
      )}
    </>
  );
}
