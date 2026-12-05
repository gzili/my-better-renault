import { formatTimeAgo } from "@/lib/format-time-ago";

const NOW = new Date("2026-12-01T12:00:00Z");
const secondsBefore = (seconds: number) => new Date(NOW.getTime() - seconds * 1000);

describe("formatTimeAgo", () => {
  it.each([
    [0, "less than a minute ago"],
    [59, "less than a minute ago"],
    [60, "1 minute ago"],
    [4 * 60 + 59, "4 minutes ago"],
    [59 * 60 + 59, "59 minutes ago"],
    [60 * 60, "1 hour ago"],
    [3 * 3600 + 1800, "3 hours ago"],
    [23 * 3600 + 3599, "23 hours ago"],
    [24 * 3600, "yesterday"],
    [47 * 3600, "yesterday"],
    [48 * 3600, "2 days ago"],
    [30 * 24 * 3600, "30 days ago"],
  ])("formats %i seconds ago as %j", (seconds, expected) => {
    expect(formatTimeAgo(secondsBefore(seconds), NOW)).toBe(expected);
  });

  it("treats times ahead of now (clock skew) as less than a minute ago", () => {
    expect(formatTimeAgo(secondsBefore(-300), NOW)).toBe("less than a minute ago");
  });
});
