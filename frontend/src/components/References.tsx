import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useSession } from "../auth/Session";
import { text, title, type Entity } from "../lib/model";
const Context = createContext<
  ((key: string, value: string) => Promise<string>) | null
>(null);
const resources: Record<string, string> = {
  productId: "products",
  product_id: "products",
  warehouseId: "warehouses",
  sourceWarehouseId: "warehouses",
  destinationWarehouseId: "warehouses",
  supplierId: "external-partners",
  supplier_id: "external-partners",
  recipientId: "external-partners",
  batchId: "batches",
};
export function References({
  companyId,
  children,
}: {
  companyId: string;
  children: ReactNode;
}) {
  const { request } = useSession();
  const cache = useMemo(
    () => new Map<string, Promise<string>>(),
    [companyId, request],
  );
  const resolve = useCallback(
    (key: string, value: string) => {
      const resource = resources[key];
      if (!resource || !/^\w{8}-\w{4}-\w{4}-\w{4}-\w{12}$/.test(value))
        return Promise.resolve(value);
      const path = `/companies/${companyId}/${resource}/${value}`;
      if (!cache.has(path))
        cache.set(
          path,
          request<Entity>(path)
            .then(title)
            .catch(() => value),
        );
      return cache.get(path)!;
    },
    [cache, companyId, request],
  );
  return <Context.Provider value={resolve}>{children}</Context.Provider>;
}
export function ReferenceValue({
  field,
  value,
}: {
  field: string;
  value: unknown;
}) {
  const resolve = useContext(Context);
  const original = text(value);
  const [name, setName] = useState(original);
  useEffect(() => {
    let active = true;
    setName(original);
    if (resolve && resources[field])
      resolve(field, original).then((v) => {
        if (active) setName(v);
      });
    return () => {
      active = false;
    };
  }, [resolve, field, original]);
  return <span title={original}>{name || "—"}</span>;
}
