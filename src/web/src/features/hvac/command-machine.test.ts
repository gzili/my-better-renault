import {
  commandReducer,
  INITIAL_COMMAND_STATE,
  toCommandPhase,
  type CommandEvent,
  type CommandState,
} from "@/features/hvac/command-machine";
import type { HvacStatus } from "@/features/hvac/hvac-control-view";

const BASELINE = "2026-12-01T06:00:00Z";
const LATER = "2026-12-01T06:00:20Z";
const EARLIER = "2026-12-01T05:59:00Z";

function status(state: HvacStatus["state"], lastUpdateTime: string | null): HvacStatus {
  return { state, lastUpdateTime, outsideTemperature: -5, socThreshold: 15 };
}

function run(...events: CommandEvent[]): CommandState {
  return events.reduce(commandReducer, INITIAL_COMMAND_STATE);
}

const startConfirming: CommandEvent[] = [
  { type: "started", action: "start", lastUpdateTime: BASELINE },
  { type: "accepted" },
];

describe("commandReducer", () => {
  it("starts idle", () => {
    expect(toCommandPhase(INITIAL_COMMAND_STATE)).toEqual({ phase: "idle" });
  });

  it("is sending once a command starts, and confirming once Renault accepts it", () => {
    const sending = run({ type: "started", action: "stop", lastUpdateTime: BASELINE });
    expect(toCommandPhase(sending)).toEqual({ phase: "sending", action: "stop" });

    expect(toCommandPhase(commandReducer(sending, { type: "accepted" }))).toEqual({
      phase: "confirming",
      action: "stop",
    });
  });

  it("fails with the error's code when the command is rejected", () => {
    const state = run(
      { type: "started", action: "start", lastUpdateTime: BASELINE },
      { type: "rejected", code: "busy" },
    );

    expect(toCommandPhase(state)).toEqual({ phase: "failed", action: "start", code: "busy" });
  });

  it("returns to idle when a blocking error rejects the command: the blocked screen takes over", () => {
    const state = run(
      { type: "started", action: "start", lastUpdateTime: BASELINE },
      { type: "rejected", code: null },
    );

    expect(toCommandPhase(state)).toEqual({ phase: "idle" });
  });

  describe("while confirming", () => {
    it("confirms when the timestamp advanced past the baseline and the state matches the target", () => {
      const state = run(...startConfirming, { type: "statusReceived", status: status("on", LATER) });

      expect(toCommandPhase(state)).toEqual({ phase: "confirmed", action: "start" });
    });

    it("confirms a stop when the car reports off", () => {
      const state = run(
        { type: "started", action: "stop", lastUpdateTime: BASELINE },
        { type: "accepted" },
        { type: "statusReceived", status: status("off", LATER) },
      );

      expect(toCommandPhase(state)).toEqual({ phase: "confirmed", action: "stop" });
    });

    it("keeps confirming when the state matches but the timestamp has not advanced", () => {
      const same = run(...startConfirming, { type: "statusReceived", status: status("on", BASELINE) });
      const older = run(...startConfirming, { type: "statusReceived", status: status("on", EARLIER) });

      expect(toCommandPhase(same).phase).toBe("confirming");
      expect(toCommandPhase(older).phase).toBe("confirming");
    });

    it("keeps confirming when the timestamp advanced but the state does not match", () => {
      const off = run(...startConfirming, { type: "statusReceived", status: status("off", LATER) });
      const unknown = run(...startConfirming, { type: "statusReceived", status: status("unknown", LATER) });

      expect(toCommandPhase(off).phase).toBe("confirming");
      expect(toCommandPhase(unknown).phase).toBe("confirming");
    });

    it("compares instants, not strings", () => {
      // Same instant as BASELINE, written differently: not an advance.
      const sameInstant = run(...startConfirming, {
        type: "statusReceived",
        status: status("on", "2026-12-01T06:00:00.000Z"),
      });
      // Later instant whose string sorts before BASELINE.
      const laterWithOffset = run(...startConfirming, {
        type: "statusReceived",
        status: status("on", "2026-12-01T05:30:00-01:00"),
      });

      expect(toCommandPhase(sameInstant).phase).toBe("confirming");
      expect(toCommandPhase(laterWithOffset).phase).toBe("confirmed");
    });

    it("confirms any reported timestamp when the shown status had none", () => {
      const state = run(
        { type: "started", action: "start", lastUpdateTime: null },
        { type: "accepted" },
        { type: "statusReceived", status: status("on", EARLIER) },
      );

      expect(toCommandPhase(state).phase).toBe("confirmed");
    });

    it("never confirms a sample without a timestamp", () => {
      const state = run(...startConfirming, { type: "statusReceived", status: status("on", null) });

      expect(toCommandPhase(state).phase).toBe("confirming");
    });

    it("is unconfirmed when the window elapses without a match", () => {
      const state = run(
        ...startConfirming,
        { type: "statusReceived", status: status("off", LATER) },
        { type: "windowElapsed" },
      );

      expect(toCommandPhase(state)).toEqual({ phase: "unconfirmed", action: "start" });
    });
  });

  it("ignores status while sending: Renault has not accepted the command yet", () => {
    const state = run(
      { type: "started", action: "start", lastUpdateTime: BASELINE },
      { type: "statusReceived", status: status("on", LATER) },
    );

    expect(toCommandPhase(state)).toEqual({ phase: "sending", action: "start" });
  });

  it.each<[string, CommandEvent[]]>([
    ["confirmed", [...startConfirming, { type: "statusReceived", status: status("on", LATER) }]],
    ["unconfirmed", [...startConfirming, { type: "windowElapsed" }]],
    [
      "failed",
      [
        { type: "started", action: "start", lastUpdateTime: BASELINE },
        { type: "rejected", code: "rate_limited" },
      ],
    ],
  ])("returns from %s to idle on fresh status", (_, events) => {
    const state = run(...events, { type: "statusReceived", status: status("off", LATER) });

    expect(toCommandPhase(state)).toEqual({ phase: "idle" });
  });

  it("starts a new command from a resting phase", () => {
    const state = run(
      ...startConfirming,
      { type: "windowElapsed" },
      {
        type: "started",
        action: "start",
        lastUpdateTime: BASELINE,
      },
    );

    expect(toCommandPhase(state)).toEqual({ phase: "sending", action: "start" });
  });

  it("ignores events that do not belong to the current phase", () => {
    const sending = run({ type: "started", action: "start", lastUpdateTime: BASELINE });
    const confirming = run(...startConfirming);

    expect(run({ type: "accepted" })).toBe(INITIAL_COMMAND_STATE);
    expect(run({ type: "windowElapsed" })).toBe(INITIAL_COMMAND_STATE);
    expect(commandReducer(sending, { type: "windowElapsed" })).toBe(sending);
    expect(commandReducer(confirming, { type: "accepted" })).toBe(confirming);
    expect(commandReducer(confirming, { type: "rejected", code: "busy" })).toBe(confirming);
    expect(commandReducer(confirming, { type: "started", action: "stop", lastUpdateTime: BASELINE })).toBe(
      confirming,
    );
  });
});
