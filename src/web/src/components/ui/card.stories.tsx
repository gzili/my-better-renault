import type { Meta, StoryObj } from "@storybook/react-vite";

import { Card, CardContent } from "@/components/ui/card";

const meta = {
  component: Card,
} satisfies Meta<typeof Card>;

export default meta;
type Story = StoryObj<typeof meta>;

// The app uses Card with CardContent only; add parts here when a view starts using them.
export const Sizes: Story = {
  render: () => (
    <div className="flex flex-col gap-4">
      <Card>
        <CardContent>default</CardContent>
      </Card>
      <Card size="sm">
        <CardContent>sm</CardContent>
      </Card>
    </div>
  ),
};
