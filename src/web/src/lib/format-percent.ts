// One decimal at most: Renault's threshold has been observed as a whole number, but its type allows fractions.
const number = new Intl.NumberFormat("en", { maximumFractionDigits: 1 });

export function formatPercent(value: number): string {
  return `${number.format(value)}%`;
}
