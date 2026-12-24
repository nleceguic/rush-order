import axios from 'axios'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

export type SplitMode = 'Full' | 'Equal' | 'Items'
export type BillLineState = 'Unpaid' | 'Reserved' | 'Paid'
export type WalletMethod = 'Card' | 'ApplePay' | 'GooglePay'

export interface BillLine {
  orderItemId: string
  orderId:     string
  name:        string
  quantity:    number
  modifiers:   string[]
  lineTotal:   number
  state:       BillLineState
}

/** The table's unpaid rounds and what the guests have paid or are paying right now. */
export interface TableBill {
  tableId:          string
  tableName:        string
  rounds:           number
  currency:         string
  total:            number
  paid:             number
  reserved:         number
  remaining:        number
  isSettled:        boolean
  /** Set once a guest splits equally or by dish: the rest of the table follows suit. */
  splitMode:        SplitMode | null
  splitParts:       number | null
  equalSharesTaken: number
  lines:            BillLine[]
}

export interface StartPaymentRequest {
  mode:           SplitMode
  splitParts?:    number
  orderItemIds?:  string[]
  tipAmount:      number
  /** What the screen showed; the server refuses to charge anything else. */
  expectedAmount: number
  method:         WalletMethod
}

export interface StartedPayment {
  paymentId:     string
  clientSecret:  string
  amount:        number
  tipAmount:     number
  chargedAmount: number
  currency:      string
}

export type PaymentStatus = 'Pending' | 'Completed' | 'Failed' | 'Cancelled' | 'Refunded'

export interface BillPayment {
  id:             string
  tableId:        string | null
  status:         PaymentStatus
  splitMode:      SplitMode | null
  amount:         number
  tipAmount:      number
  chargedAmount:  number
  currency:       string
  failureReason:  string | null
  receiptEmailed: boolean
  /** The rounds the payment went towards, oldest first. */
  orderIds:       string[]
}

export const billKey = (tableId: string | undefined) => ['bill', tableId] as const
export const billPaymentKey = (paymentId: string | undefined) => ['bill-payment', paymentId] as const

export async function fetchBill(tableId: string): Promise<TableBill> {
  const { data } = await apiClient.get<TableBill>(ENDPOINTS.tables.bill(tableId))
  return data
}

export async function startPayment(tableId: string, request: StartPaymentRequest): Promise<StartedPayment> {
  const { data } = await apiClient.post<StartedPayment>(ENDPOINTS.tables.billPayments(tableId), request)
  return data
}

/** Closes a bill whose rounds add up to nothing, as staff do at the till. */
export async function closeEmptyBill(tableId: string): Promise<void> {
  await apiClient.post(ENDPOINTS.tables.billClose(tableId))
}

export async function fetchPayment(paymentId: string): Promise<BillPayment> {
  const { data } = await apiClient.get<BillPayment>(ENDPOINTS.payments.bill(paymentId))
  return data
}

export async function cancelPayment(paymentId: string): Promise<void> {
  await apiClient.post(ENDPOINTS.payments.cancel(paymentId))
}

export async function emailReceipt(paymentId: string, email: string): Promise<void> {
  await apiClient.post(ENDPOINTS.payments.receipt(paymentId), { email })
}

export async function fetchPublishableKey(): Promise<string> {
  const { data } = await apiClient.get<{ publishableKey: string }>(ENDPOINTS.payments.config)
  return data.publishableKey
}

/** Why the server refused a payment (bill.items_unavailable, bill.busy…), or null for any other failure. */
export function refusalCode(error: unknown): string | null {
  if (!axios.isAxiosError(error) || error.response?.status !== 422) return null
  const errors = (error.response.data as { errors?: unknown } | undefined)?.errors
  return Array.isArray(errors) && typeof errors[0] === 'string' ? errors[0] : null
}
