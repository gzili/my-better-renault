import type { Meta, StoryObj } from "@storybook/react-vite";

import { CommandAlert } from "@/commands/command-alert";

const meta = {
  title: "Commands/Command alert",
  component: CommandAlert<string>,
  args: {
    phase: { kind: "unconfirmed", command: "Start" },
    failedTitle: (command) => `${command} failed`,
  },
} satisfies Meta<typeof CommandAlert<string>>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Unconfirmed: Story = {};
export const UnconfirmedWithHint: Story = {
  args: { unconfirmedHint: "If the battery is at or below 15%, the car may refuse climate control." },
};
export const Failed: Story = { args: { phase: { kind: "failed", command: "Start", code: "busy" } } };
