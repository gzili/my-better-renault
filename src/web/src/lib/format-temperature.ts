// "en" like the copy; one decimal at most because Renault's resolution is unknown.
// signDisplay "negative" avoids "-0 °C" for values that round to zero.
const number = new Intl.NumberFormat("en", {
  maximumFractionDigits: 1,
  signDisplay: "negative",
  useGrouping: false,
});

export function formatTemperature(celsius: number | null): string {
  return celsius === null ? "—" : `${number.format(celsius)} °C`;
}
