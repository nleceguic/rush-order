import { useQuery } from '@tanstack/react-query'
import { billKey, fetchBill, type TableBill } from '../api'

/** The table's bill. Kept fresh by BillUpdated on the table's live connection. */
export function useTableBill(tableId: string | undefined) {
  return useQuery<TableBill>({
    queryKey: billKey(tableId),
    queryFn:  () => fetchBill(tableId ?? ''),
    enabled:  tableId !== undefined,
    staleTime: 0,
  })
}
