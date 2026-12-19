import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { ActionButton } from "@/components/action-button";
import { ModeFan2 } from "@/components/icons/mode-fan-2";

const meta = {
  title: "Components/Action button",
  component: ActionButton,
  args: {
    "aria-label": "Climate",
    children: <ModeFan2 aria-hidden className="size-6 text-muted-foreground" />,
    onClick: fn(),
  },
} satisfies Meta<typeof ActionButton>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Enabled: Story = {};
export const Busy: Story = { args: { busy: true } };
export const Unavailable: Story = { args: { disabled: true } };
