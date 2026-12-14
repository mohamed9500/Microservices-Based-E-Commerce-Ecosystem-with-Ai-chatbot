import { useState } from 'react';
import { ErrorState, PageTitle, Pagination, Spinner, StatusPill } from '../components/Ui';
import { api, ApiError, qs } from '../lib/api';
import { money, shortDate, shortId } from '../lib/format';
import { useAsync, useDebounced } from '../lib/hooks';
import type { Order, Paged } from '../lib/types';
import { toast } from '../store/toast';
import { ConfirmDialog, Modal, Table } from './shared';

const STATUSES = ['', 'Pending', 'AwaitingPayment', 'Confirmed', 'Shipped', 'Delivered', 'Cancelled'];
const CAN_CANCEL = ['Pending', 'AwaitingPayment', 'Confirmed'];

export default function OrdersAdmin() {
  const [status, setStatus] = useState('');
  const [q, setQ] = useState('');
  const dq = useDebounced(q);
  const [page, setPage] = useState(1);
  const [open, setOpen] = useState<Order | null>(null);
  const [reason, setReason] = useState('');
  const [confirmCancel, setConfirmCancel] = useState(false);
  const list = useAsync((signal) => api<Paged<Order>>(`/api/admin/orders${qs({ status, q: dq, page, pageSize: 15 })}`, { signal }), [status, dq, page]);

  const move = async (o: Order, to: 'Shipped' | 'Delivered') => {
    try { await api(`/api/admin/orders/${o.id}/status`, { method: 'PUT', body: { status: to } }); toast.success(`Order marked ${to}.`); setOpen(null); list.reload(); }
    catch (e) { toast.error(e instanceof ApiError ? e.message : 'Failed.'); }
  };

  // Reject an order before it ships (the only way to refuse a cash-on-delivery order). The stock is released and a
  // card payment that already went through is flagged for refund.
  const reject = async (o: Order) => {
    if (!reason.trim()) { toast.error('Write the reason for cancelling this order first.'); return; }
    try {
      await api(`/api/admin/orders/${o.id}/cancel`, { method: 'POST', body: { reason: reason.trim() } });
      toast.success('Order cancelled.');
      setOpen(null); setReason(''); list.reload();
    } catch (e) { toast.error(e instanceof ApiError ? e.message : 'Failed.'); }
  };

  // Cash on delivery: the courier brought the money back, so it stops counting as money still owed.
  const collect = async (o: Order) => {
    try { await api(`/api/admin/orders/${o.id}/collect`, { method: 'POST' }); toast.success('Cash marked as collected.'); setOpen(null); list.reload(); }
    catch (e) { toast.error(e instanceof ApiError ? e.message : 'Failed.'); }
  };

  return (
    <>
      <PageTitle>Orders</PageTitle>
      <div className="admin-toolbar">
        <input className="input max-w-xs" placeholder="Search customer or email" aria-label="Search orders" value={q} onChange={(e) => { setQ(e.target.value); setPage(1); }} />
        <select className="input max-w-[12rem]" aria-label="Status filter" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}>{STATUSES.map((s) => <option key={s} value={s}>{s || 'All statuses'}</option>)}</select>
      </div>
      {list.loading ? <Spinner /> : list.error ? <ErrorState message={list.error} onRetry={list.reload} /> : (
        <>
          <Table head={['Order', 'Customer', 'Date', 'Total', 'Status', '']} empty={list.data!.items.length === 0}>
            {list.data!.items.map((o) => (
              <tr key={o.id}><td className="td font-medium">#{shortId(o.id)}</td><td className="td">{o.customerName}<span className="block text-xs text-slate-500">{o.userEmail}</span></td>
                <td className="td">{shortDate(o.createdAtUtc)}</td><td className="td">{money(o.total, o.currency)}</td><td className="td"><StatusPill status={o.status} /></td>
                <td className="td"><button className="text-brand-700 hover:underline" onClick={() => { setReason(''); setOpen(o); }}>Details</button></td></tr>
            ))}
          </Table>
          <Pagination page={list.data!.page} totalPages={list.data!.totalPages} onChange={setPage} />
        </>
      )}
      {open && (
        <Modal title={`Order #${shortId(open.id)}`} onClose={() => setOpen(null)}>
          <div className="space-y-3 text-sm">
            <p><StatusPill status={open.status} /> {open.failureReason && <span className="text-red-600">{open.failureReason}</span>}</p>
            <p>{open.shipName}, {open.shipLine1}, {open.shipCity} {open.shipPostalCode}, {open.shipCountry} · {open.shipPhone}</p>
            <ul className="divide-y">{open.items.map((i) => <li key={i.productId} className="flex justify-between py-1.5"><span>{i.quantity} × {i.name}</span><span>{money(i.lineTotal, open.currency)}</span></li>)}</ul>
            <p className="text-end font-bold">Total {money(open.total, open.currency)} {open.paymentIsMock && <span className="text-xs font-normal text-amber-700">(mock payment)</span>}</p>
            <p>Payment: <strong>{open.paymentMethod}</strong>
              {open.chargedAmount != null && open.chargedCurrency && open.chargedCurrency !== open.currency && <> · charged {money(open.chargedAmount, open.chargedCurrency)}</>}
              {open.paymentMethod === 'cash_on_delivery' && <> · {open.moneyCollectedAtUtc ? `cash collected ${shortDate(open.moneyCollectedAtUtc)}` : 'cash NOT collected yet'}</>}
            </p>
            <div className="flex flex-wrap justify-end gap-3">
              {open.paymentMethod === 'cash_on_delivery' && !open.moneyCollectedAtUtc && ['Confirmed', 'Shipped', 'Delivered'].includes(open.status) && (
                <button className="btn-secondary" onClick={() => collect(open)}>Mark cash collected</button>
              )}
              {open.status === 'Confirmed' && <button className="btn-primary" onClick={() => move(open, 'Shipped')}>Mark as shipped</button>}
              {open.status === 'Shipped' && <button className="btn-primary" onClick={() => move(open, 'Delivered')}>Mark as delivered</button>}
            </div>
            {CAN_CANCEL.includes(open.status) && (
              <div className="border-t pt-3">
                <label className="block font-medium" htmlFor="cancel-reason">Cancel this order</label>
                <p className="mb-2 text-xs text-slate-500">The stock is released and the customer is emailed the reason. A card payment that already went through is flagged for refund.</p>
                <div className="flex gap-2">
                  <input id="cancel-reason" className="input flex-1" placeholder="Reason (sent to the customer)" value={reason} onChange={(e) => setReason(e.target.value)} />
                  <button className="btn-danger" onClick={() => setConfirmCancel(true)}>Cancel order</button>
                </div>
              </div>
            )}
          </div>
        </Modal>
      )}
      {confirmCancel && open && (
        <ConfirmDialog
          title={"Cancel order #" + shortId(open.id) + "?"}
          description="The order will be cancelled, stock will be released, and the customer will receive the reason entered above."
          confirmLabel="Confirm cancellation"
          onCancel={() => setConfirmCancel(false)}
          onConfirm={() => {
            const order = open;
            setConfirmCancel(false);
            void reject(order);
          }}
        />
      )}
    </>
  );
}
