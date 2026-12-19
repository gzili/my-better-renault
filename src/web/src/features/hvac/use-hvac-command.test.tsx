import { useQuery } from "@tanstack/react-query";
import { act } from "@testing-library/react";
import { delay, HttpResponse } from "msw";

import { CONFIRMATION_WINDOW_MS, POLL_PERIOD_MS } from "@/commands/command-constants";
import { batteryStatusQueryOptions } from "@/features/battery/queries";
import { hvacStatusQueryOptions } from "@/features/hvac/queries";
import { matchesHvacCommand, useHvacCommand } from "@/features/hvac/use-hvac-command";
import {
  accepted,
  BATTERY_STATUS,
  batteryStatusHandler,
  HVAC_STATUS_OFF,
  HVAC_STATUS_ON,
  hvacStartHandler,
  hvacStatusHandler,
  hvacStopHandler,
} from "@/test/api-handlers";
import { server } from "@/test/msw-server";
import { renderHookWithAppProviders } from "@/test/render-with-app-providers";

/** Simulated Renault latency per request, deliberately slow. */
const LATENCY_MS = 3_000;

/** Advances fake time and lets every promise and render it unblocks settle. */
async function advance(ms: number) {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

/** Request 0 is the page load. */
function statusRequests(respond: (index: number) => Response) {
  let count = 0;
  server.use(
    hvacStatusHandler(async () => {
      const index = count++;
      await delay(LATENCY_MS);
      return respond(index);
    }),
  );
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

/** The page hosts the status and battery queries and runs the command; the hook needs all mounted. */
async function renderLoaded() {
  const rendered = renderHookWithAppProviders(() => {
    useQuery(hvacStatusQueryOptions());
    useQuery(batteryStatusQueryOptions());
    return useHvacCommand();
  });
  await advance(LATENCY_MS);
  return rendered;
}

describe("matchesHvacCommand", () => {
  it.each([
    ["start", "on", true],
    ["start", "off", false],
    ["stop", "off", true],
    ["stop", "on", false],
  ] as const)("%s with the car reporting %s: %s", (action, state, expected) => {
    const command = action === "start" ? { action, temperature: 21 } : { action };

    expect(matchesHvacCommand(command, { ...HVAC_STATUS_OFF, state })).toBe(expected);
  });
});

// Polling, the window and failures: use-command.test.tsx.
describe("useHvacCommand", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("starts with the temperature and confirms once the car reports on", async () => {
    let body: unknown;
    server.use(
      hvacStartHandler(async ({ request }) => {
        body = await request.json();
        return accepted();
      }),
    );
    statusRequests((i) => HttpResponse.json(i === 0 ? HVAC_STATUS_OFF : HVAC_STATUS_ON));
    const { result } = await renderLoaded();

    act(() => {
      result.current.start(22);
    });
    await advance(POLL_PERIOD_MS + LATENCY_MS);

    expect(body).toEqual({ temperature: 22 });
    expect(result.current.phase).toEqual({
      kind: "confirmed",
      command: { action: "start", temperature: 22 },
    });
  });

  it("sends Stop", async () => {
    let stops = 0;
    server.use(
      hvacStopHandler(() => {
        stops++;
        return accepted();
      }),
    );
    statusRequests(() => HttpResponse.json(HVAC_STATUS_ON));
    const { result } = await renderLoaded();

    act(() => {
      result.current.stop();
    });
    await advance(0);

    expect(stops).toBe(1);
    expect(result.current.phase).toEqual({ kind: "confirming", command: { action: "stop" } });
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
    expect(result.current.phase.kind).toBe("confirming");
    expect(battery.count).toBe(1);

    await advance(POLL_PERIOD_MS + LATENCY_MS);
    expect(result.current.phase.kind).toBe("confirmed");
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
    expect(result.current.phase.kind).toBe("unconfirmed");
    await advance(0);
    expect(battery.count).toBe(2);

    await advance(CONFIRMATION_WINDOW_MS);
    expect(battery.count).toBe(2);
  });
});
