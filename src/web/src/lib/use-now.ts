import { useEffect, useState } from "react";

// "X ago" copy changes per minute at most: half a minute never skips a value and lags by ≤ 30 s.
const TICK_MS = 30_000;

/** The current time, re-rendering every 30 s so relative times stay true. Never fetches. */
export function useNow(): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const id = setInterval(() => {
      setNow(new Date());
    }, TICK_MS);
    return () => {
      clearInterval(id);
    };
  }, []);
  return now;
}
