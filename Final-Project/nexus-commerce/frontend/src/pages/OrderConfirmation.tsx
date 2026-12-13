import { useEffect } from 'react';
import { Link, Navigate, useParams, useSearchParams } from 'react-router-dom';
import { ErrorState, Spinner } from '../components/Ui';
import { api } from '../lib/api';
import { money, shortDate, shortId } from '../lib/format';
import { useAsync } from '../lib/hooks';
import { useT } from '../lib/i18n';
import { payText } from '../lib/paymentText';
import type { Order } from '../lib/types';
import { useCart } from '../store/cart';

/**
 * "Payment successful" page shown right after checkout (mock / cash on delivery) and after Paymob sends the
 * customer back. Orders are confirmed asynchronously, so it waits for the confirmation before saying so.
 * Built only from the existing components and classes, so it matches the rest of the store.
 */
export default function OrderConfirmation() {
  const { id = '' } = useParams();
  const [search] = useSearchParams();
  const { t, lang } = useT();
  const p = payText(lang);
  const order = useAsync((signal) => api<Order>(`/api/orders/${id}`, { signal }), [id]);

  // The order is confirmed: the cart service has just emptied the ordered items, so re-read the cart rather than
  // guessing. A payment that failed or expired leaves the basket untouched.
  useEffect(() => {
    if (order.data?.status === 'Confirmed') useCart.getState().refresh().catch(() => undefined);
  }, [order.data?.status]);

  const inFlight = order.data && (order.data.status === 'Pending' || order.data.status === 'AwaitingPayment');
  useEffect(() => {
    if (!inFlight) return;
    const timer = setInterval(() => order.reload(), 2000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [inFlight]);

  if (order.loading && !order.data) return <Spinner />;
  if (order.error || !order.data) return <div className="container-page py-10"><ErrorState message={order.error ?? 'Order not found'} onRetry={order.reload} /></div>;
  const o = order.data;

  // Declined or cancelled: the order page explains why and lets the customer retry.
  if (o.status === 'Cancelled') return <Navigate to={`/orders/${o.id}`} replace />;

  const viewOrder = <Link to={`/orders/${o.id}`} className="btn-primary">{p.viewOrder}</Link>;

  if (inFlight) {
    return (
      <div className="container-page py-10">
        <div className="card flex flex-col items-center gap-4 px-6 py-10 text-center">
          <Spinner label={p.confirming} />
          {search.get('payment') === 'pending' && <p role="status" className="rounded-lg bg-indigo-50 px-4 py-3 text-sm text-indigo-900">{p.pending}</p>}
          <Link to={`/orders/${o.id}`} className="btn-secondary">{p.viewOrder}</Link>
        </div>
      </div>
    );
  }

  const isCod = o.paymentMethod === 'cash_on_delivery';
  const method = o.paymentMethod === 'paymob_card' ? p.card : isCod ? p.cod : p.mockMethod;

  return (
    <div className="container-page py-8">
      <section className="card flex flex-col items-center gap-3 px-6 py-10 text-center" aria-labelledby="order-confirmed-title">
        <div className="text-5xl" aria-hidden>{isCod ? '📦' : '✅'}</div>
        <h1 id="order-confirmed-title" className="text-2xl font-bold">{isCod ? p.successCodTitle : p.successTitle}</h1>
        <p className="text-slate-600">{isCod ? p.successCodThanks : p.successThanks}</p>
        <dl className="mt-2 grid w-full max-w-xl gap-3 text-sm sm:grid-cols-3">
          <div><dt className="text-slate-500">{p.orderNumber}</dt><dd className="font-semibold">#{shortId(o.id)}</dd></div>
          <div><dt className="text-slate-500">{isCod ? p.amountDue : p.amountPaid}</dt><dd className="font-semibold">{money(o.total, o.currency, lang)}</dd></div>
          <div><dt className="text-slate-500">{p.paymentMethod}</dt><dd className="font-semibold">{method}</dd></div>
          {/* The provider can charge another currency than the one the store prices in (USD order, EGP charge). */}
          {o.chargedAmount != null && o.chargedCurrency && o.chargedCurrency !== o.currency && (
            <div><dt className="text-slate-500">{p.charged}</dt><dd className="font-semibold">{money(o.chargedAmount, o.chargedCurrency, lang)}</dd></div>
          )}
        </dl>
      </section>

      <div className="mt-6 grid gap-6 lg:grid-cols-[1fr_20rem]">
        <section aria-label={p.items}>
          <ul className="card divide-y divide-slate-100">
            {o.items.map((i) => (
              <li key={i.productId} className="flex items-center gap-4 p-3">
                <img src={i.imageUrl} alt="" className="h-16 w-16 rounded-lg object-cover" />
                <span className="flex-1 font-medium">{i.name}<span className="block text-xs text-slate-500">{i.quantity} × {money(i.unitPrice, o.currency, lang)}</span></span>
                <span className="font-semibold">{money(i.lineTotal, o.currency, lang)}</span>
              </li>
            ))}
          </ul>
        </section>
        <aside className="space-y-4">
          <div className="card space-y-1 p-4 text-sm">
            <div className="flex justify-between"><span>{t('cart.subtotal')}</span><span>{money(o.subtotal, o.currency, lang)}</span></div>
            <div className="flex justify-between"><span>{t('checkout.shippingFee')}</span><span>{o.shippingFee === 0 ? t('checkout.free') : money(o.shippingFee, o.currency, lang)}</span></div>
            <div className="flex justify-between border-t pt-2 text-base font-bold"><span>{t('checkout.total')}</span><span>{money(o.total, o.currency, lang)}</span></div>
          </div>
          <div className="card p-4 text-sm"><h2 className="mb-1 font-semibold">{t('checkout.shipping')}</h2>{o.shipName}<br />{o.shipLine1}<br />{o.shipCity} {o.shipPostalCode}<br />{o.shipCountry}<p className="mt-2 text-slate-500">{shortDate(o.createdAtUtc, lang)}</p></div>
          <div className="flex flex-col gap-2">
            {viewOrder}
            <Link to="/products" className="btn-secondary">{p.backToStore}</Link>
          </div>
        </aside>
      </div>
    </div>
  );
}
