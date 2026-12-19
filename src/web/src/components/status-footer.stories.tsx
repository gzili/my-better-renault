import type { Meta, StoryObj } from "@storybook/react-vite";

import { StatusFooter } from "@/components/status-footer";

const NOW = new Date("2026-12-01T07:00:00Z");
const secondsAgo = (seconds: number) => new Date(NOW.getTime() - seconds * 1000);

const meta = {
  title: "Components/Status footer",
  component: StatusFooter,
  args: {
    status: {
      kind: "loaded",
      status: { lastUpdateTime: secondsAgo(4 * 60).toISOString() },
      checkedAt: secondsAgo(30),
    },
    now: NOW,
  },
} satisfies Meta<typeof StatusFooter>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loaded: Story = {};
export const Loading: Story = { args: { status: { kind: "loading" } } };
export const CheckedOnly: Story = { args: { layout: "checkedOnly" } };
export const Inline: Story = { args: { layout: "inline" } };
export const InlineLoading: Story = { args: { layout: "inline", status: { kind: "loading" } } };
