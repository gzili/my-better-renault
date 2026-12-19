import type { Meta, StoryObj } from "@storybook/react-vite";

import { Slider } from "@/components/ui/slider";

const meta = {
  component: Slider,
} satisfies Meta<typeof Slider>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Variants: Story = {
  render: () => (
    <div className="flex flex-col gap-8">
      <Slider aria-label="Middle" defaultValue={[50]} />
      <Slider aria-label="Minimum" defaultValue={[0]} />
      <Slider aria-label="Disabled" defaultValue={[50]} disabled />
    </div>
  ),
};
