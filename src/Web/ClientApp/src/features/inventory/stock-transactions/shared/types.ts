export interface StockTransactionItem { id: number; code: string; name: string; }
export interface StockTransactionWarehouse { id: number; name: string; }
export interface StockTransactionLocation { id: number; name: string; }
export interface StockTransactionUnit { id: number; name: string; code?: string; }

export interface StockTransaction {
  id: number;
  transactionNumber: string;
  transactionType: string;
  transactionDate: string;
  referenceType?: string | null;
  referenceId?: number | null;
  referenceNumber?: string | null;
  warehouseId: number;
  warehouse?: StockTransactionWarehouse | null;
  locationId: number;
  location?: StockTransactionLocation | null;
  itemId: number;
  item?: StockTransactionItem | null;
  unitId: number;
  unit?: StockTransactionUnit | null;
  quantity: number;
  unitCost?: number | null;
  totalCost?: number | null;
  notes?: string | null;
  isReversed: boolean;
}

export interface PaginatedList<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}