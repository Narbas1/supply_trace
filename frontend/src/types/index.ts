export interface Company {
  id: string;
  name: string;
  role?: string;
  roles?: string[];
}
export interface User {
  id: string;
  name: string;
  email: string;
  companies: Company[];
}
export interface Page<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}
export interface Dashboard {
  warehouses: number;
  batches: number;
  draftProduction: number;
  dispatchedShipments: number;
  openIncidents: number;
  cache?: { status: string };
}
export interface CatalogItem {
  id: string;
  name: string;
  status: string;
  sku?: string;
  productType?: string;
  unit?: string;
  category?: string;
  description?: string;
  address?: string;
}
export type Request = <T>(path: string, init?: RequestInit) => Promise<T>;
