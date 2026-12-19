import {
  INITIAL_COMMAND_STATE,
  commandReducer as reduce,
  toCommandPhase,
  type CommandEvent,
  type CommandState,
} from "@/commands/command-machine";

/** A minimal command: ask for a value, and the status reports one. */
type TestValue = "on" | "off";
interface TestStatus {
  value: TestValue;
  lastUpdateTime: string;
}
type State = CommandState<TestValue>;
type Event = CommandEvent<TestValue, TestStatus>;

const commandReducer = (state: State, event: Event): State =>
  reduce(state, event, (command, reported) => reported.value === command);

const BASELINE = "2026-12-01T06:00:00Z";
const LATER = "2026-12-01T06:00:20Z";
const EARLIER = "2026-12-01T05:59:00Z";

function status(value: TestValue, lastUpdateTime: string): TestStatus {
  return { value, lastUpdateTime };
}

function run(...events: Event[]): State {
  return events.reduce<State>(commandReducer, INITIAL_COMMAND_STATE);
}

const startConfirming: Event[] = [
  { type: "started", command: "on", lastUpdateTime: BASELINE },
  { type: "accepted" },
];

describe("commandReducer", () => {
  it("starts idle", () => {
    expect(toCommandPhase(INITIAL_COMMAND_STATE)).toEqual({ kind: "idle" });
  });

  it("is sending once a command starts, and confirming once Renault accepts it", () => {
    const sending = run({ type: "started", command: "off", lastUpdateTime: BASELINE });
    expect(toCommandPhase(sending)).toEqual({ kind: "sending", command: "off" });

    expect(toCommandPhase(commandReducer(sending, { type: "accepted" }))).toEqual({
      kind: "confirming",
      command: "off",
    });
  });

  it("fails with the error's code when the command is rejected", () => {
    const state = run(
      { type: "started", command: "on", lastUpdateTime: BASELINE },
      { type: "rejected", code: "busy" },
    );

    expect(toCommandPhase(state)).toEqual({ kind: "failed", command: "on", code: "busy" });
  });

  it("returns to idle when a blocking error rejects the command: the blocked screen takes over", () => {
    const state = run(
      { type: "started", command: "on", lastUpdateTime: BASELINE },
      { type: "rejected", code: null },
    );

    expect(toCommandPhase(state)).toEqual({ kind: "idle" });
  });

  describe("while confirming", () => {
    it("confirms when the timestamp advanced past the baseline and the values match the command", () => {
      const state = run(...startConfirming, { type: "statusReceived", status: status("on", LATER) });

      expect(toCommandPhase(state)).toEqual({ kind: "confirmed", command: "on" });
    });

    it("matches against the command that was sent", () => {
      const state = run(
        { type: "started", command: "off", lastUpdateTime: BASELINE },
        { type: "accepted" },
        { type: "statusReceived", status: status("off", LATER) },
      );

      expect(toCommandPhase(state)).toEqual({ kind: "confirmed", command: "off" });
    });

    it("keeps confirming when the values match but the timestamp has not advanced", () => {
      const same = run(...startConfirming, { type: "statusReceived", status: status("on", BASELINE) });
      const older = run(...startConfirming, { type: "statusReceived", status: status("on", EARLIER) });

      expect(toCommandPhase(same).kind).toBe("confirming");
      expect(toCommandPhase(older).kind).toBe("confirming");
    });

    it("keeps confirming when the timestamp advanced but the values do not match", () => {
      const off = run(...startConfirming, { type: "statusReceived", status: status("off", LATER) });

      expect(toCommandPhase(off).kind).toBe("confirming");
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

      expect(toCommandPhase(sameInstant).kind).toBe("confirming");
      expect(toCommandPhase(laterWithOffset).kind).toBe("confirmed");
    });

    it("is unconfirmed when the window elapses without a match", () => {
      const state = run(
        ...startConfirming,
        { type: "statusReceived", status: status("off", LATER) },
        { type: "windowElapsed" },
      );

      expect(toCommandPhase(state)).toEqual({ kind: "unconfirmed", command: "on" });
    });
  });

  it("ignores status while sending: Renault has not accepted the command yet", () => {
    const state = run(
      { type: "started", command: "on", lastUpdateTime: BASELINE },
      { type: "statusReceived", status: status("on", LATER) },
    );

    expect(toCommandPhase(state)).toEqual({ kind: "sending", command: "on" });
  });

  it.each<[string, Event[]]>([
    ["confirmed", [...startConfirming, { type: "statusReceived", status: status("on", LATER) }]],
    ["unconfirmed", [...startConfirming, { type: "windowElapsed" }]],
    [
      "failed",
      [
        { type: "started", command: "on", lastUpdateTime: BASELINE },
        { type: "rejected", code: "rate_limited" },
      ],
    ],
  ])("returns from %s to idle on fresh status", (_, events) => {
    const state = run(...events, { type: "statusReceived", status: status("off", LATER) });

    expect(toCommandPhase(state)).toEqual({ kind: "idle" });
  });

  it("starts a new command from a resting phase", () => {
    const state = run(
      ...startConfirming,
      { type: "windowElapsed" },
      {
        type: "started",
        command: "on",
        lastUpdateTime: BASELINE,
      },
    );

    expect(toCommandPhase(state)).toEqual({ kind: "sending", command: "on" });
  });

  it("ignores events that do not belong to the current phase", () => {
    const sending = run({ type: "started", command: "on", lastUpdateTime: BASELINE });
    const confirming = run(...startConfirming);

    expect(run({ type: "accepted" })).toBe(INITIAL_COMMAND_STATE);
    expect(run({ type: "windowElapsed" })).toBe(INITIAL_COMMAND_STATE);
    expect(commandReducer(sending, { type: "windowElapsed" })).toBe(sending);
    expect(commandReducer(confirming, { type: "accepted" })).toBe(confirming);
    expect(commandReducer(confirming, { type: "rejected", code: "busy" })).toBe(confirming);
    expect(commandReducer(confirming, { type: "started", command: "off", lastUpdateTime: BASELINE })).toBe(
      confirming,
    );
  });
});
