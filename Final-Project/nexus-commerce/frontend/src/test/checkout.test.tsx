import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import Checkout from '../pages/Checkout';
import type { Cart, PaymentMethodsInfo } from '../lib/types';
import { useAuth } from '../store/auth';
import { useCart } from '../store/cart';

const cart: Cart = {
  items: [{ productId: 'p1', sku: 'SKU-1', name: 'Wireless Headphones', imageUrl: '/x.svg', unitPrice: 50, quantity: 2, lineTotal: 100 }],
  itemCount: 2, subtotal: 100, currency: 'USD', warnings: [],
};

const methods = (allowMock: boolean, card = true): PaymentMethodsInfo => ({
  methods: [
    ...(card ? [{ id: 'paymob_card', kind: 'card' as const }] : []),
    { id: 'cash_on_delivery', kind: 'cod' as const },
    ...(allowMock ? [{ id: 'mock_success', kind: 'mock' as const }, { id: 'mock_decline', kind: 'mock' as const }] : []),
  ],
  allowMock,
  paymob: { enabled: card, testMode: false, currency: 'EGP' },
});

const show = (info: PaymentMethodsInfo) => {
  vi.stubGlobal('fetch', vi.fn().mockImplementation(async (url: string) => {
    if (String(url).includes('/api/payments/methods')) return new Response(JSON.stringify(info), { status: 200 });
    return new Response(JSON.stringify(cart), { status: 200 });
  }));
  render(<MemoryRouter><Checkout /></MemoryRouter>);
};

describe('checkout payment options', () => {
  beforeEach(() => {
    useAuth.setState({ token: 'tok', user: null });
    useCart.setState({ cart, loading: false });
  });
  afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

  it('never offers a demo payment on a live store', async () => {
    show(methods(false));
    expect(await screen.findByText(/Pay by card \(Paymob\)/)).toBeInTheDocument();
    expect(screen.getByText(/Cash on delivery/)).toBeInTheDocument();
    expect(screen.queryByText('Simulate successful payment')).not.toBeInTheDocument();
    expect(screen.queryByText('Simulate declined payment')).not.toBeInTheDocument();
    expect(screen.queryByText('Demo payment (no card)')).not.toBeInTheDocument();
  });

  it('offers the demo payment where the store allows it', async () => {
    show(methods(true));
    expect(await screen.findByText('Simulate successful payment')).toBeInTheDocument();
    expect(screen.getByText('Simulate declined payment')).toBeInTheDocument();
  });

  it('asks cash-on-delivery customers to confirm their phone', async () => {
    show(methods(false));
    expect(await screen.findByText(/Cash on delivery/)).toBeInTheDocument();
    expect(screen.queryByText(/I confirm this phone number/)).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('radio', { name: /Cash on delivery/ }));
    expect(await screen.findByText(/I confirm this phone number/)).toBeInTheDocument();
  });
});
