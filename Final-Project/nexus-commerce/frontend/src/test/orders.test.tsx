import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Order, OrderStatus, Payment } from '../lib/types';
import { OrderDetailPage } from '../pages/Orders';
import { useAuth } from '../store/auth';

const ORDER_ID = 'a1b2c3d4-0000-4000-8000-000000000001';

const order = (status: OrderStatus): Order => ({
  id: ORDER_ID, status, subtotal: 100, shippingFee: 5, total: 105, currency: 'USD', paymentMethod: 'paymob_card', paymentIsMock: false,
  shipName: 'Sara Ali', shipLine1: '1 Nile St', shipCity: 'Cairo', shipPostalCode: '11511', shipCountry: 'Egypt', shipPhone: '01000000000',
  createdAtUtc: '2026-12-13T10:00:00Z', updatedAtUtc: '2026-12-13T10:00:00Z',
  items: [{ productId: 'p1', sku: 'SKU-1', name: 'Wireless Headphones', imageUrl: '/x.svg', unitPrice: 50, quantity: 2, lineTotal: 100 }],
});

const payment = (status: string): Payment => ({
  id: 'pay-1', orderId: ORDER_ID, amount: 105, currency: 'USD', provider: 'paymob', isMock: false, status,
  createdAtUtc: '2026-12-13T10:00:00Z', notice: '', paymentMethod: 'paymob_card', canPay: false,
});

/** Paymob sent the browser back with ?payment=...; the order itself decides what the customer is told. */
const show = (o: Order, pay: Payment | null = null, entry = `/orders/${ORDER_ID}?payment=success`) => {
  vi.stubGlobal('fetch', vi.fn().mockImplementation(async (url: string) => {
    if (String(url).includes('/api/payments/order/')) {
      return pay ? new Response(JSON.stringify(pay), { status: 200 }) : new Response('null', { status: 404 });
    }
    return new Response(JSON.stringify(o), { status: 200 });
  }));
  render(
    <MemoryRouter initialEntries={[entry]}>
      <Routes>
        <Route path="/orders/:id" element={<OrderDetailPage />} />
        <Route path="/products" element={<p>products page</p>} />
      </Routes>
    </MemoryRouter>,
  );
};

describe('order details payment banner', () => {
  beforeEach(() => useAuth.setState({ token: 'tok', user: null }));
  afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

  it('never says "payment received" on a cancelled order', async () => {
    show(order('Cancelled'));
    expect(await screen.findByText(/This order was cancelled/)).toBeInTheDocument();
    expect(screen.queryByText(/Payment received/)).not.toBeInTheDocument();
    expect(screen.getByText(/the store will refund it/i)).toBeInTheDocument();
  });

  it('confirms a paid order normally', async () => {
    show(order('Confirmed'));
    expect(await screen.findByText(/Payment received/)).toBeInTheDocument();
  });

  it('offers a way back to the store when the pay window ran out', async () => {
    show(order('Cancelled'), payment('Expired'));
    expect(await screen.findByText(/The time to pay for this order ran out/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Place the order again' })).toHaveAttribute('href', '/products');
  });
});
