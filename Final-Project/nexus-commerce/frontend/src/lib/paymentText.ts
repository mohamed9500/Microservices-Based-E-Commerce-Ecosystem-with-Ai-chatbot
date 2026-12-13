import type { Lang } from './i18n';

/**
 * Texts for the card checkout (Paymob). Kept beside i18n.ts so that file stays untouched;
 * both languages must have the same keys (checked by a test).
 */
const en = {
  title: 'Payment',
  card: 'Pay by card (Paymob)',
  cardHint: 'You will pay on Paymob\'s secure page. We never see your card details.',
  testMode: 'TEST MODE: use a Paymob test card. No real money is charged.',
  mockTitle: 'Demo payment (no card)',
  mockSuccess: 'Simulate successful payment',
  mockDecline: 'Simulate declined payment',
  placeAndPay: 'Place order and pay',
  waitingCard: 'Your items are reserved. Pay by card to confirm the order.',
  preparing: 'Preparing your payment...',
  payNow: 'Pay now by card',
  opening: 'Opening the payment page...',
  paid: 'Payment received. Thank you! Your order is being confirmed.',
  declined: 'The card payment did not go through. You can try again.',
  pending: 'Paymob is still processing your payment. This page updates automatically.',
  invalid: 'We could not verify the payment result. Check your order below.',
  payBefore: 'Please pay before',
  charged: 'Amount charged',
  refund: 'This order was cancelled after payment; the store will refund it.',
  inFlightMock: 'We are reserving your items and processing the (mock) payment. This page updates automatically.',
};

const ar: typeof en = {
  title: 'الدفع',
  card: 'الدفع بالبطاقة (Paymob)',
  cardHint: 'ستدفع على صفحة Paymob الآمنة. لا نرى بيانات بطاقتك أبدًا.',
  testMode: 'وضع تجريبي: استخدم بطاقة Paymob التجريبية. لا يتم خصم أي مبلغ حقيقي.',
  mockTitle: 'دفع تجريبي (بدون بطاقة)',
  mockSuccess: 'محاكاة دفع ناجح',
  mockDecline: 'محاكاة دفع مرفوض',
  placeAndPay: 'تأكيد الطلب والدفع',
  waitingCard: 'تم حجز منتجاتك. ادفع بالبطاقة لتأكيد الطلب.',
  preparing: 'جارٍ تجهيز الدفع...',
  payNow: 'ادفع الآن بالبطاقة',
  opening: 'جارٍ فتح صفحة الدفع...',
  paid: 'تم استلام الدفع. شكرًا لك! جارٍ تأكيد طلبك.',
  declined: 'لم تتم عملية الدفع بالبطاقة. يمكنك المحاولة مرة أخرى.',
  pending: 'ما زالت Paymob تعالج الدفع. تتحدث هذه الصفحة تلقائيًا.',
  invalid: 'لم نتمكن من التحقق من نتيجة الدفع. راجع طلبك بالأسفل.',
  payBefore: 'يرجى الدفع قبل',
  charged: 'المبلغ المدفوع',
  refund: 'تم إلغاء هذا الطلب بعد الدفع؛ سيقوم المتجر برد المبلغ.',
  inFlightMock: 'جارٍ حجز منتجاتك ومعالجة الدفع (التجريبي). تتحدث هذه الصفحة تلقائيًا.',
};

export const paymentTexts: Record<Lang, typeof en> = { en, ar };
export const payText = (lang: Lang) => paymentTexts[lang] ?? en;
