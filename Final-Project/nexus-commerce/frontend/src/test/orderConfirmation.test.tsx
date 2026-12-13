import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Order, OrderStatus } from '../lib/types';
import OrderConfirmation from '../pages/OrderConfirmation';
import { useAuth } from '../store/auth';

const ORDER_ID = 'a1b2c3d4-0000-4000-8000-000000000001';

const order = (paymentMethod: string, status: OrderStatus = 'Confirmed'): Order => ({
  id: ORDER_ID, status, subtotal: 100, shippingFee: 5, total: 105, currency: 'USD', paymentMethod, paymentIsMock: false,
  shipName: 'Sara Ali', shipLine1: '1 Nile St', shipCity: 'Cairo', shipPostalCode: '11511', shipCountry: 'Egypt', shipPhone: '01000000000',
  createdAtUtc: '2026-12-13T10:00:00Z', updatedAtUtc: '2026-12-13T10:00:00Z',
  items: [{ productId: 'p1', sku: 'SKU-1', name: 'Wireless Headphones', imageUrl: '/x.svg', unitPrice: 50, quantity: 2, lineTotal: 100 }],
});

const show = (o: Order) => {
  vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => new Response(JSON.stringify(o), { status: 200 })));
  render(
    <MemoryRouter initialEntries={[`/order-confirmation/${ORDER_ID}`]}>
      <Routes>
        <Route path="/order-confirmation/:id" element={<OrderConfirmation />} />
        <Route path="/orders/:id" element={<p>order details page</p>} />
      </Routes>
    </MemoryRouter>,
  );
};

describe('order confirmation page', () => {
  beforeEach(() => useAuth.setState({ token: 'tok', user: null }));
  afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); });

  it('shows a successful card payment with order number, amount and items', async () => {
    show(order('paymob_card'));
    expect(await screen.findByRole('heading', { name: 'Payment successful' })).toBeInTheDocument();
    expect(screen.getByText('#A1B2C3D4')).toBeInTheDocument();
    expect(screen.getByText('Amount paid')).toBeInTheDocument();
    expect(screen.getByText('Pay by card (Paymob)')).toBeInTheDocument();
    expect(screen.getByText('Wireless Headphones')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'View order details' })).toHaveAttribute('href', `/orders/${ORDER_ID}`);
    expect(screen.getByRole('link', { name: 'Back to store' })).toHaveAttribute('href', '/products');
  });

  it('shows the amount the card was actually charged when the provider used another currency', async () => {
    show({ ...order('paymob_card'), chargedAmount: 5062.5, chargedCurrency: 'EGP' });
    expect(await screen.findByText('Amount charged')).toBeInTheDocument();
    expect(screen.getByText(/5,062\.50/)).toBeInTheDocument();
  });

  it('does not repeat the amount when it was charged in the store currency', async () => {
    show({ ...order('paymob_card'), chargedAmount: 105, chargedCurrency: 'USD' });
    expect(await screen.findByRole('heading', { name: 'Payment successful' })).toBeInTheDocument();
    expect(screen.queryByText('Amount charged')).not.toBeInTheDocument();
  });

  it('tells cash-on-delivery buyers what to pay on delivery', async () => {
    show(order('cash_on_delivery'));
    expect(await screen.findByRole('heading', { name: 'Order confirmed' })).toBeInTheDocument();
    expect(screen.getByText('Amount to pay on delivery')).toBeInTheDocument();
    expect(screen.getByText('Cash on delivery')).toBeInTheDocument();
    expect(screen.queryByText('Payment successful')).not.toBeInTheDocument();
  });

  it('waits while the order is still being confirmed', async () => {
    show(order('cash_on_delivery', 'Pending'));
    expect(await screen.findByText('Confirming your order...')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Order confirmed' })).not.toBeInTheDocument();
  });

  it('sends a cancelled or declined order to its details page', async () => {
    show(order('mock_decline', 'Cancelled'));
    expect(await screen.findByText('order details page')).toBeInTheDocument();
  });
});
