import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { BlockedScreen } from "@/app/blocked-screen";

const meta = {
  title: "App/Blocked screen",
  component: BlockedScreen,
  parameters: { pageColumn: false },
  args: { code: "auth_required", onReload: fn() },
} satisfies Meta<typeof BlockedScreen>;

export default meta;
type Story = StoryObj<typeof meta>;

export const AuthRequired: Story = {};

export const RenaultNotConfigured: Story = { args: { code: "renault_not_configured" } };
