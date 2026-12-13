import { describe, expect, it } from 'vitest';
import { paymentTexts, payText } from '../lib/paymentText';

describe('card payment texts', () => {
  it('English and Arabic have the same keys, none empty', () => {
    expect(Object.keys(paymentTexts.ar).sort()).toEqual(Object.keys(paymentTexts.en).sort());
    for (const lang of ['en', 'ar'] as const) for (const v of Object.values(paymentTexts[lang])) expect(v.trim()).not.toBe('');
  });

  it('picks the right language', () => {
    expect(payText('ar').payNow).toBe(paymentTexts.ar.payNow);
    expect(payText('en').payNow).toBe('Pay now by card');
  });
});
