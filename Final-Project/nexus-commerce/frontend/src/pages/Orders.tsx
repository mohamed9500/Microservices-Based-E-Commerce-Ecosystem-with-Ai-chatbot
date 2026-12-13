import { useEffect, useRef } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { EmptyState, ErrorState, Pagination, PageTitle, Spinner, StatusPill } from '../components/Ui';
import { api, ApiError } from '../lib/api';
import { money, shortDate, shortId } from '../lib/format';
import { useAsync } from '../lib/hooks';
import { useT } from '../lib/i18n';
import { payText } from '../lib/paymentText';
import type { Order, Paged, Payment } from '../lib/types';
import { useCart } from '../store/cart';
import { toast } from '../store/toast';
import { useState } from 'react';

export function OrdersPage() {
  const { t, lang } = useT();
  const [page, setPage] = useState(1);
  const list = useAsync((signal) => api<Paged<Order>>(`/api/orders?page=${page}&pageSize=10`, { signal }), [page]);
  if (list.loading) return <Spinner />;
  if (list.error) return <div className="container-page py-10"><ErrorState message={list.error} onRetry={list.reload} /></div>;
  return (
    <div className="container-page py-8">
      <PageTitle>{t('orders.title')}</PageTitle>
      {list.data!.items.length === 0 ? <EmptyState icon="📦" title={t('orders.empty')} action={<Link to="/products" className="btn-primary">{t('cart.continue')}</Link>} /> : (
        <>
          <ul className="space-y-3">
            {list.data!.items.map((o) => (
              <li key={o.id}>
                <Link to={`/orders/${o.id}`} className="card flex flex-wrap items-center justify-between gap-3 p-4 hover:border-brand-500">
                  <div><p className="font-semibold">#{shortId(o.id)}</p><p className="text-sm text-slate-500">{shortDate(o.createdAtUtc, lang)} · {o.items.reduce((n, i) => n + i.quantity, 0)} items</p></div>
                  <StatusPill status={o.status} />
                  <span className="font-semibold">{money(o.total, o.currency, lang)}</span>
                </Link>
              </li>
            ))}
          </ul>
          <Pagination page={list.data!.page} totalPages={list.data!.totalPages} onChange={setPage} />
        </>
      )}
    </div>
  );
}

const STEPS = ['Pending', 'AwaitingPayment', 'Confirmed', 'Shipped', 'Delivered'] as const;

export function OrderDetailPage() {
  const { id = '' } = useParams();
  const { t, lang } = useT();
  const p = payText(lang);
  const [search, setSearch] = useSearchParams();
  const result = search.get('payment'); // set by the Paymob return redirect
  const autoPay = search.get('pay') === '1'; // set by the checkout page for card payments
  const [paying, setPaying] = useState(false);
  const autoPayDone = useRef(false);
  const order = useAsync((signal) => api<Order>(`/api/orders/${id}`, { signal }), [id]);
  const payment = useAsync((signal) => api<Payment>(`/api/payments/order/${id}`, { signal }).catch(() => undefined), [id, order.data?.status]);

  // Orders are confirmed asynchronously (saga): poll while the order is still in flight.
  const inFlight = order.data && (order.data.status === 'Pending' || order.data.status === 'AwaitingPayment');
  useEffect(() => {
    if (!inFlight) return;
    const timer = setInterval(() => { order.reload(); payment.reload(); }, 2000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [inFlight]);

  // Card payment: ask the server for a Paymob checkout page for this order (the amount is decided server-side).
  const payByCard = async () => {
    const o = order.data;
    if (!o || paying) return;
    setPaying(true);
    try {
      const res = await api<{ checkoutUrl: string }>(`/api/payments/order/${id}/checkout`, {
        method: 'POST',
        body: { fullName: o.shipName, phone: o.shipPhone, street: o.shipLine1, city: o.shipCity, country: o.shipCountry, postalCode: o.shipPostalCode },
      });
      window.location.assign(res.checkoutUrl);
    } catch (e) {
      toast.error(e instanceof ApiError ? e.message : 'Could not open the payment page.');
      setPaying(false);
    }
  };

  // Coming straight from checkout with a card payment: open Paymob as soon as the items are reserved.
  useEffect(() => {
    if (!autoPay || autoPayDone.current || !payment.data?.canPay) return;
    autoPayDone.current = true;
    const next = new URLSearchParams(search); next.delete('pay'); setSearch(next, { replace: true });
    payByCard();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [autoPay, payment.data?.canPay]);

  // Paid: the cart service has emptied the ordered items, so re-read the cart. A cancelled or expired order keeps it.
  useEffect(() => {
    if (order.data?.status === 'Confirmed') useCart.getState().refresh().catch(() => undefined);
  }, [order.data?.status]);

  const cancel = async () => {
    try { await api(`/api/orders/${id}/cancel`, { method: 'POST' }); toast.success('Order cancelled.'); order.reload(); }
    catch (e) { toast.error(e instanceof ApiError ? e.message : 'Could not cancel the order.'); }
  };

  if (order.loading && !order.data) return <Spinner />;
  if (order.error || !order.data) return <div className="container-page py-10"><ErrorState message={order.error ?? 'Order not found'} onRetry={order.reload} /></div>;
  const o = order.data;
  const stepIndex = STEPS.indexOf(o.status as (typeof STEPS)[number]);
  const isCard = o.paymentMethod === 'paymob_card';
  const isCod = o.paymentMethod === 'cash_on_delivery';
  const pay = payment.data;
  // Never show "payment received" on an order that was cancelled: that payment has to be refunded instead.
  const banner = o.status === 'Cancelled' && result === 'success' ? { cls: 'bg-amber-50 text-amber-900', text: p.refundStarted }
    : result === 'success' ? { cls: 'bg-emerald-50 text-emerald-900', text: p.paid }
    : result === 'refund' ? { cls: 'bg-amber-50 text-amber-900', text: p.refundStarted }
    : result === 'failed' ? { cls: 'bg-red-50 text-red-800', text: p.declined }
    : result === 'pending' ? { cls: 'bg-indigo-50 text-indigo-900', text: p.pending }
    : result === 'invalid' ? { cls: 'bg-amber-50 text-amber-900', text: p.invalid } : null;

  return (
    <div className="container-page py-8">
      <PageTitle sub={shortDate(o.createdAtUtc, lang)}>Order #{shortId(o.id)} <StatusPill status={o.status} /></PageTitle>
      {banner && <p role="status" className={`mb-4 rounded-lg px-4 py-3 text-sm ${banner.cls}`}>{banner.text}</p>}
      {inFlight && !isCard && <p role="status" className="mb-4 rounded-lg bg-indigo-50 px-4 py-3 text-sm text-indigo-900">{isCod ? p.inFlightCod : p.inFlightMock}</p>}
      {inFlight && isCard && (!pay || pay.canPay) && (
        <div role="status" className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-lg bg-indigo-50 px-4 py-3 text-sm text-indigo-900">
          <span>{pay?.canPay ? p.waitingCard : p.preparing}{pay?.payBeforeUtc && <> {p.payBefore} {new Date(pay.payBeforeUtc).toLocaleTimeString(lang)}</>}</span>
          {pay?.canPay && <button className="btn-primary" onClick={payByCard} disabled={paying}>{paying ? p.opening : `💳 ${p.payNow}`}</button>}
        </div>
      )}
      {o.status === 'Cancelled' && <p role="alert" className="mb-4 rounded-lg bg-red-50 px-4 py-3 text-sm text-red-800">This order was cancelled. {o.failureReason}</p>}
      {pay?.status === 'Expired' && (
        <p role="status" className="mb-4 rounded-lg bg-amber-50 px-4 py-3 text-sm text-amber-900">
          {p.expired} <Link to="/products" className="font-semibold underline">{p.expiredAction}</Link>
        </p>
      )}
      {o.status !== 'Cancelled' && (
        <ol className="mb-6 grid grid-cols-5 gap-2 text-center text-xs" aria-label="Order progress">
          {STEPS.map((s, i) => <li key={s} className={`rounded-lg px-1 py-2 ${i <= stepIndex ? 'bg-brand-600 font-semibold text-white' : 'bg-slate-200 text-slate-600'}`}>{s === 'AwaitingPayment' ? 'Payment' : s}</li>)}
        </ol>
      )}
      <div className="grid gap-6 lg:grid-cols-[1fr_20rem]">
        <ul className="card divide-y divide-slate-100">
          {o.items.map((i) => (
            <li key={i.productId} className="flex items-center gap-4 p-3">
              <img src={i.imageUrl} alt="" className="h-16 w-16 rounded-lg object-cover" />
              <Link to={`/products/${i.productId}`} className="flex-1 font-medium hover:text-brand-700">{i.name}<span className="block text-xs text-slate-500">{i.quantity} × {money(i.unitPrice, o.currency, lang)}</span></Link>
              <span className="font-semibold">{money(i.lineTotal, o.currency, lang)}</span>
            </li>
          ))}
        </ul>
        <aside className="space-y-4">
          <div className="card space-y-1 p-4 text-sm">
            <div className="flex justify-between"><span>{t('cart.subtotal')}</span><span>{money(o.subtotal, o.currency, lang)}</span></div>
            <div className="flex justify-between"><span>{t('checkout.shippingFee')}</span><span>{o.shippingFee === 0 ? t('checkout.free') : money(o.shippingFee, o.currency, lang)}</span></div>
            <div className="flex justify-between border-t pt-2 text-base font-bold"><span>{t('checkout.total')}</span><span>{money(o.total, o.currency, lang)}</span></div>
          </div>
          <div className="card p-4 text-sm"><h2 className="mb-1 font-semibold">{t('checkout.shipping')}</h2>{o.shipName}<br />{o.shipLine1}<br />{o.shipCity} {o.shipPostalCode}<br />{o.shipCountry}</div>
          {pay && (
            <div className="card space-y-1 p-4 text-sm">
              <h2 className="mb-1 font-semibold">{p.title}</h2>
              <p>Status: <strong>{pay.status}</strong>{isCard && <> · {p.card}</>}{isCod && <> · {p.cod}</>}</p>
              {pay.chargedAmount != null && pay.chargedCurrency && <p>{p.charged}: <strong>{money(pay.chargedAmount, pay.chargedCurrency, lang)}</strong></p>}
              {pay.canPay && pay.failureReason && <p className="text-red-700">{p.declined}</p>}
              {pay.status === 'RefundRequired' && <p className="text-amber-800">{p.refund}</p>}
              {pay.notice && <p className="mt-1 rounded bg-amber-50 p-2 text-xs text-amber-900">{pay.notice}</p>}
              {pay.canPay && <button className="btn-primary mt-2 w-full" onClick={payByCard} disabled={paying}>{paying ? p.opening : p.payNow}</button>}
            </div>
          )}
          {['Pending', 'AwaitingPayment', 'Confirmed'].includes(o.status) && <button className="btn-danger w-full" onClick={cancel}>{t('orders.cancel')}</button>}
        </aside>
      </div>
    </div>
  );
}
