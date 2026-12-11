export type Role = 'Customer' | 'StoreOwner' | 'DeliveryPersonnel' | 'Administrator'
export type Approval = 'NotRequired' | 'Pending' | 'Approved' | 'Rejected'

export interface Me {
  id: string; name: string; email: string; role: Role; approval: Approval
  rejectionReason: string | null; canOperate: boolean; storeName: string | null; workingArea: string | null
  deliveryAddress: string | null; canDeliverNationwide: boolean
  isSuspended: boolean; suspensionReason: string | null
}
export interface Registration {
  id: string; name: string; email: string; role: Role; createdAt: string
  storeName: string | null; workingArea: string | null; deliveryAddress: string | null; canDeliverNationwide: boolean; vehicleDetails: string | null
  documents: { id: string; type: 'CommercialRegisterOrTaxCard' | 'StorePhoto' | 'SellingLicense' | 'NationalId' | 'NationalIdFront' | 'NationalIdBack'; fileName: string; size: number }[]
}
export interface Config {
  minPasswordLength: number; maxDocumentBytes: number; maxFilesPerDocumentType: number
  areas: { code: string; en: string; ar: string }[]
  demoCatalogEnabled: boolean
}
export interface DemoProduct {
  id: string; storeOwnerId: string; quantity: number; lowStockThreshold: number; isAvailable: boolean
  expiryDate: string | null
  name: string; nameAr: string; brand: string; category: string; categoryAr: string
  description: string; descriptionAr: string; price: number
  images: ProductImage[]; rating: number; reviewCount: number
  reviews: { rating: number; comment: string; createdAt: string }[] | null
}
export interface ProductImage { id: string; url: string }
export interface DemoStore {
  storeOwnerId: string
  slug: string; name: string; owner: string; description: string; descriptionAr: string
  rating: number; reviewCount: number
  products: DemoProduct[]; reviews: { rating: number; comment: string; createdAt: string }[] | null
}
export interface DemoDeliveryPerson {
  slug: string; name: string; description: string; descriptionAr: string
  rating: number; completedDeliveries: number; reviews: string[] | null
}
export interface DemoCatalogData { stores: DemoStore[]; deliveryPersonnel: DemoDeliveryPerson[] }
export interface Complaint {
  id: string; customer: string; email: string; type: string
  subject: string; details: string; orderId: string; productId: string | null
  storeOwnerId: string | null; deliveryPersonnelId: string | null; createdAt: string
  targetAt: string; overdue: boolean; status: 'Open' | 'InReview' | 'Resolved' | 'Rejected'
  classification: string | null; reply: string | null; decision: string | null
  refundAmount: number | null; feeResponsibility: string | null
}
export interface FieldError { field: string; code: string }
export interface ProductInput {
  name: string; nameAr: string; brand: string; category: string; categoryAr: string
  description: string; descriptionAr: string; price: number; quantity: number; lowStockThreshold: number
  expiryDate: string
}
export interface OrderItem { productId: string; productName: string; unitPrice: number; quantity: number }
export interface MarketplaceOrder {
  id: string; status: 'Confirmed' | 'Preparing' | 'ReadyForPickup' | 'PickedUp' | 'InTransit' | 'Arrived' | 'Delivered' | 'Completed' | 'DeliveryFailed' | 'ReturnedToStore' | 'Cancelled'; storeName: string; courierName: string | null
  destinationAddress: string; destinationArea: string; phoneNumber: string; additionalPhoneNumber: string | null
  paymentMethod: string; destinationLatitude: number | null; destinationLongitude: number | null
  currentLatitude: number | null; currentLongitude: number | null; createdAt: string; deliveredAt: string | null; completedAt: string | null
  cancelledBy: string | null; cancelledAt: string | null; cancellationReason: string | null
  refundAmount: number | null; deliveryFeeResponsibility: string | null
  deliveryExceptionReason: string | null; deliveryExceptionAt: string | null
  returnToStoreAt: string | null; deliveryResolutionStatus: 'Pending' | 'Rescheduled' | 'ReturnedToStore' | 'Refunded' | 'Cancelled'
  deliveryResolutionNote: string | null; deliveryResolutionAt: string | null
  items: OrderItem[]; subtotal: number; deliveryFee: number; estimatedDeliveryTimeMinutes: number; total: number
  timeline: { status: string; changedBy: string | null; note: string; changedAt: string }[]
}
export interface ChatMessage { id: string; senderId: string; message: string; createdAt: string }
export interface DeliveryFeeQuote { storeOwnerId: string; fee: number; estimatedDeliveryMinutes: number }

export class ApiError extends Error {
  constructor(public status: number, public errors: FieldError[]) { super(errors[0]?.code) }
}

export function toErrors(e: unknown): FieldError[] {
  return e instanceof ApiError ? e.errors : [{ field: '', code: 'server_error' }]
}

export async function api<T = void>(path: string, body?: unknown, method: 'POST' | 'PUT' = 'POST'): Promise<T> {
  const init: RequestInit = { headers: { 'X-GlowCare': '1' } }
  if (body !== undefined) {
    init.method = method
    if (body instanceof FormData) init.body = body
    else {
      init.body = JSON.stringify(body)
      init.headers = { ...init.headers, 'Content-Type': 'application/json' }
    }
  }
  let response: Response
  try { response = await fetch(`/api${path}`, init) }
  catch { throw new ApiError(0, [{ field: '', code: 'network' }]) }
  if (!response.ok) {
    const problem = await response.json().catch(() => null)
    const fallback = response.status === 413 ? 'file_too_large' : 'server_error'
    throw new ApiError(response.status, problem?.errors ?? [{ field: '', code: fallback }])
  }
  return (response.status === 204 ? undefined : await response.json()) as T
}
