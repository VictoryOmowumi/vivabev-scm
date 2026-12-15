// Series colours for the reports charts: the --series-* tokens in index.css, a pair validated as colour-blind safe
// in light and dark mode. Ordered is green, invoiced (spent) is blue, everywhere on the page.
export const SERIES = {
  ordered: { label: 'Ordered', className: 'bg-series-ordered', fill: 'var(--series-ordered)' },
  invoiced: { label: 'Invoiced', className: 'bg-series-invoiced', fill: 'var(--series-invoiced)' },
} as const
