/** @type {import('tailwindcss').Config} */
export default {
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
  ],
  theme: {
    extend: {
      colors: {
        zu: {
          primary: '#2570D8',
          'primary-dark': '#1D58A7',
          burgundy: '#4D372C',
          canvas: '#F7F4F0',
          card: '#FFFFFF',
          subtle: '#F8FAFC',
          border: '#E2E8F0',
          text: '#0F172A',
          'text-muted': '#64748B'
        },
        status: {
          success: '#15803D',
          'success-bg': '#F0FDF4',
          warning: '#D97706',
          'warning-bg': '#FFFBEB',
          danger: '#DC2626',
          'danger-bg': '#FEF2F2',
          info: '#2570D8',
          'info-bg': '#EFF6FF'
        }
      },
      fontFamily: {
        arabic: ['Cairo', 'sans-serif'],
        sans: ['Inter', 'Cairo', 'sans-serif'],
        mono: ['JetBrains Mono', 'monospace']
      }
    },
  },
  plugins: [],
}

