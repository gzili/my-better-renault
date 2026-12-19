import type { Meta, StoryObj } from "@storybook/react-vite";
import { fn } from "storybook/test";

import { HvacButtonView } from "@/features/hvac/hvac-button-view";
import { hvacButtonExamples as examples } from "@/features/hvac/hvac-button-view.examples";

const meta = {
  title: "HVAC/Button",
  component: HvacButtonView,
  args: { ...examples.inactive, onOpen: fn() },
} satisfies Meta<typeof HvacButtonView>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Loading: Story = { args: examples.loading };
export const NoStatus: Story = { args: examples.noStatus };
export const Inactive: Story = { args: examples.inactive };
export const Starting: Story = { args: examples.starting };
export const Active: Story = { args: examples.active };
export const Stopping: Story = { args: examples.stopping };
