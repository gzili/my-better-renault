import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { RefreshFabView } from "@/app/refresh-fab-view";

const meta = {
  title: "App/Refresh FAB",
  component: RefreshFabView,
  args: { refreshing: false, onRefresh: fn() },
} satisfies Meta<typeof RefreshFabView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Idle: Story = {};

export const Refreshing: Story = { args: { refreshing: true } };
