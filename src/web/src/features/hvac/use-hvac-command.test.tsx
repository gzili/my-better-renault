import { useQuery } from "@tanstack/react-query";
import { act } from "@testing-library/react";
import { delay, HttpResponse } from "msw";

import { batteryStatusQueryOptions } from "@/features/battery/queries";
import { CONFIRMATION_WINDOW_MS, MIN_POLL_GAP_MS, POLL_PERIOD_MS } from "@/features/hvac/hvac-constants";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { useHvacCommand } from "@/features/hvac/use-hvac-command";
import {
  accepted,
  BATTERY_STATUS,
  batteryStatusHandler,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  hvacStopHandler,
  problem,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderHookWithAppProviders } from "@/test/render-with-app-providers";

/** Simulated Renault latency per request, deliberately slow. */
const LATENCY_MS = 3_000;

/** Advances fake time and lets every promise and render it unblocks settle. */
async function advance(ms: number) {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

/** Records when each status request arrived, in fake time. Request 0 is the page load. */
function statusRequests(
  respond: (index: number) => Response | Promise<Response>,
  latency: (index: number) => number = () => LATENCY_MS,
) {
  const times: number[] = [];
  server.use(
    hvacStatusHandler(async () => {
      const index = times.push(Date.now()) - 1;
      await delay(latency(index));
      return respond(index);
    }),
  );
  return times;
}

function offsets(times: number[], from: number) {
  return times.map((time) => time - from);
}

/** Within a few ms: TanStack's zero-delay notify timers each advance fake time slightly. */
function around(expected: number[]): unknown[] {
  return expected.map((ms): unknown => expect.closeTo(ms, -1));
}

/** Counts battery status requests. Request 0 is the page load. */
function batteryRequests() {
  const counter = { count: 0 };
  server.use(
    batteryStatusHandler(() => {
      counter.count++;
      return HttpResponse.json(BATTERY_STATUS);
    }),
  );
  return counter;
}

/** The HVAC control hosts the status query, reads battery and runs the command; the hook needs all mounted. */
async function renderLoaded() {
  const rendered = renderHookWithAppProviders(() => {
    useQuery(hvacStatusQueryOptions());
    useQuery(batteryStatusQueryOptions());
    return useHvacCommand();
  });
  await advance(LATENCY_MS);
  return rendered;
}

describe("useHvacCommand", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("sends Start with the temperature, then confirms once the car reports the change", async () => {
    let body: unknown;
    server.use(
      hvacStartHandler(async ({ request }) => {
        body = await request.json();
        await delay(LATENCY_MS);
        return accepted();
      }),
    );
    const requests = statusRequests((i) => HttpResponse.json(i === 0 ? HVAC_STATUS_OFF : HVAC_STATUS_ON));
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(22);
    });
    expect(result.current.phase).toEqual({ phase: "sending", action: "start" });

    await advance(LATENCY_MS);
    expect(body).toEqual({ temperature: 22 });
    expect(result.current.phase).toEqual({ phase: "confirming", action: "start" });

    // The command's own call took longer than the floor, so the first poll waits only the floor.
    await advance(MIN_POLL_GAP_MS + LATENCY_MS);
    expect(result.current.phase).toEqual({ phase: "confirmed", action: "start" });

    await advance(CONFIRMATION_WINDOW_MS);
    expect(requests).toHaveLength(2);
  });

  it("refetches battery once when the command is confirmed", async () => {
    server.use(hvacStartHandler(() => accepted()));
    statusRequests((i) => HttpResponse.json(i === 0 ? HVAC_STATUS_OFF : HVAC_STATUS_ON));
    const battery = batteryRequests();
    const { result } = await renderLoaded();
    expect(battery.count).toBe(1);

    act(() => {
      result.current.start(21);
    });
    await advance(0);
    expect(result.current.phase.phase).toBe("confirming");
    expect(battery.count).toBe(1);

    await advance(POLL_PERIOD_MS + LATENCY_MS);
    expect(result.current.phase.phase).toBe("confirmed");
    expect(battery.count).toBe(2);

    await advance(CONFIRMATION_WINDOW_MS);
    expect(battery.count).toBe(2);
  });

  it("refetches battery once when the command ends unconfirmed", async () => {
    server.use(hvacStartHandler(() => accepted()));
    statusRequests(() => HttpResponse.json(HVAC_STATUS_OFF));
    const battery = batteryRequests();
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(21);
    });
    await advance(0);
    await advance(CONFIRMATION_WINDOW_MS);
    expect(result.current.phase.phase).toBe("unconfirmed");
    await advance(0);
    expect(battery.count).toBe(2);

    await advance(CONFIRMATION_WINDOW_MS);
    expect(battery.count).toBe(2);
  });

  it("starts polls one period apart when calls are fast, counting from the command's own start", async () => {
    server.use(
      hvacStopHandler(async () => {
        await delay(1_000);
        return accepted();
      }),
    );
    const requests = statusRequests(
      () => HttpResponse.json(HVAC_STATUS_ON),
      (i) => (i === 0 ? LATENCY_MS : 1_000),
    );
    const { result } = await renderLoaded();

    const sentAt = Date.now();
    act(() => {
      result.current.stop();
    });
    await advance(3 * POLL_PERIOD_MS);

    expect(offsets(requests.slice(1, 3), sentAt)).toEqual(around([POLL_PERIOD_MS, 2 * POLL_PERIOD_MS]));
  });

  it("waits at least the floor after a slow poll's response, without catching up", async () => {
    const SLOW_MS = 6_000;
    server.use(hvacStopHandler(() => accepted()));
    const requests = statusRequests(
      () => HttpResponse.json(HVAC_STATUS_ON),
      (i) => (i === 1 ? SLOW_MS : i === 0 ? LATENCY_MS : 1_000),
    );
    const { result } = await renderLoaded();

    const sentAt = Date.now();
    act(() => {
      result.current.stop();
    });
    const slowPoll = POLL_PERIOD_MS;
    const afterSlow = slowPoll + SLOW_MS + MIN_POLL_GAP_MS;
    await advance(afterSlow + 2 * POLL_PERIOD_MS);

    expect(offsets(requests.slice(1, 4), sentAt)).toEqual(
      around([slowPoll, afterSlow, afterSlow + POLL_PERIOD_MS]),
    );
  });

  it("is unconfirmed when the window ends without a match, and stops polling", async () => {
    server.use(hvacStartHandler(() => accepted()));
    const requests = statusRequests(() => HttpResponse.json(HVAC_STATUS_OFF));
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(21);
    });
    await advance(0);
    await advance(CONFIRMATION_WINDOW_MS - 1);
    expect(result.current.phase.phase).toBe("confirming");

    await advance(1);
    expect(result.current.phase).toEqual({ phase: "unconfirmed", action: "start" });

    // A poll may still be in flight at the deadline; after it, nothing more.
    await advance(LATENCY_MS);
    const polls = requests.length;
    await advance(CONFIRMATION_WINDOW_MS);
    expect(requests).toHaveLength(polls);
  });

  it("keeps polling after a failed poll", async () => {
    server.use(hvacStartHandler(() => accepted()));
    // Initial load, then a failing poll and its one retry, then the car reports on.
    statusRequests((i) =>
      i === 0
        ? HttpResponse.json(HVAC_STATUS_OFF)
        : i <= 2
          ? problem("upstream_error")
          : HttpResponse.json(HVAC_STATUS_ON),
    );
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(21);
    });
    await advance(CONFIRMATION_WINDOW_MS - 1);

    expect(result.current.phase).toEqual({ phase: "confirmed", action: "start" });
  });

  it("fails with the error's code when Renault rejects the command", async () => {
    server.use(hvacStartHandler(() => problem("busy")));
    statusRequests(() => HttpResponse.json(HVAC_STATUS_OFF));
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(21);
    });
    await advance(0);

    expect(result.current.phase).toEqual({ phase: "failed", action: "start", code: "busy" });
  });

  it("blocks the app and drops the command on a blocking error", async () => {
    server.use(hvacStopHandler(() => problem("auth_required")));
    statusRequests(() => HttpResponse.json(HVAC_STATUS_ON));
    const { result, blockedState } = await renderLoaded();

    act(() => {
      result.current.stop();
    });
    await advance(0);

    expect(result.current.phase).toEqual({ phase: "idle" });
    expect(blockedState.get()).toBe("auth_required");
  });

  it("clears a resting phase when any status fetch succeeds", async () => {
    server.use(hvacStartHandler(() => problem("rate_limited")));
    statusRequests(() => HttpResponse.json(HVAC_STATUS_OFF));
    const { result, queryClient } = await renderLoaded();
    act(() => {
      result.current.start(21);
    });
    await advance(0);
    expect(result.current.phase.phase).toBe("failed");

    // Stands in for the refresh FAB.
    void queryClient.refetchQueries();
    await advance(LATENCY_MS);

    expect(result.current.phase).toEqual({ phase: "idle" });
  });

  it("stops polling when unmounted", async () => {
    server.use(hvacStartHandler(() => accepted()));
    const requests = statusRequests(() => HttpResponse.json(HVAC_STATUS_OFF));
    const { result, unmount } = await renderLoaded();
    act(() => {
      result.current.start(21);
    });
    await advance(0);

    unmount();
    await advance(CONFIRMATION_WINDOW_MS);

    expect(requests).toHaveLength(1);
  });
});
