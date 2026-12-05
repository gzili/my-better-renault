import type { Meta, StoryObj } from "@storybook/react-vite";

import { Skeleton } from "@/components/ui/skeleton";

const meta = {
  component: Skeleton,
} satisfies Meta<typeof Skeleton>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Shapes: Story = {
  render: () => (
    <div className="flex flex-col gap-2">
      <Skeleton className="h-9 w-20" />
      <Skeleton className="h-5 w-48" />
      <Skeleton className="h-11 w-24" />
    </div>
  ),
};
