// Display names and badge tones for order and payment states (the API sends the enum names).

export const DELIVERY_PATH = ['Pending', 'Confirmed', 'Preparing', 'Shipped', 'OutForDelivery', 'Delivered']

export const ORDER_STATUSES = [...DELIVERY_PATH, 'Cancelled']

export const STATUS_LABELS = {
  Pending: 'Pending',
  Confirmed: 'Confirmed',
  Preparing: 'Preparing',
  Shipped: 'Shipped',
  OutForDelivery: 'Out for delivery',
  Delivered: 'Delivered',
  Cancelled: 'Cancelled',
}

export const STEP_LABELS = {
  Pending: 'Order placed',
  Confirmed: 'Confirmed',
  Preparing: 'Preparing',
  Shipped: 'Shipped',
  OutForDelivery: 'Out for delivery',
  Delivered: 'Delivered',
}

export const STEP_HINTS = {
  Pending: 'We received your order.',
  Confirmed: 'Payment settled and stock reserved.',
  Preparing: 'Your items are being packed.',
  Shipped: 'Handed to our courier.',
  OutForDelivery: 'The courier is on the way to you.',
  Delivered: 'Enjoy your order!',
}

export const STATUS_TONES = {
  Pending: 'warning',
  Confirmed: 'info',
  Preparing: 'info',
  Shipped: 'info',
  OutForDelivery: 'accent',
  Delivered: 'success',
  Cancelled: 'danger',
}

export function paymentLabel(status, method) {
  if (status === 'Pending' && method === 'CashOnDelivery') return 'Pay on delivery'
  return {
    Pending: 'Awaiting payment',
    // Stored by the API as "Succeeded"; shown as "Successful".
    Succeeded: 'Successful',
    Failed: 'Payment failed',
    Refunded: 'Refunded',
    Cancelled: 'Payment cancelled',
  }[status] ?? status
}

export const PAYMENT_TONES = {
  Pending: 'warning',
  Succeeded: 'success',
  Failed: 'danger',
  Refunded: '',
  Cancelled: '',
}

export const PAYMENT_METHOD_LABELS = {
  MockCard: 'Card',
  CashOnDelivery: 'Cash on delivery',
}
