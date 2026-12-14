/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      fontFamily: { sans: ['Inter', 'ui-sans-serif', 'system-ui', 'Segoe UI', 'Roboto', 'Helvetica Neue', 'Arial', 'Noto Sans Arabic', 'sans-serif'] },
      colors: { brand: { 50: '#f7f0e2', 100: '#efe3ca', 500: '#a88344', 600: '#896626', 700: '#70501d', 900: '#382912' } },
      keyframes: { fadeIn: { from: { opacity: 0, transform: 'translateY(6px)' }, to: { opacity: 1, transform: 'none' } } },
      animation: { fadeIn: 'fadeIn .25s ease-out both' },
    },
  },
  plugins: [],
};
