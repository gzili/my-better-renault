import type { Meta, StoryObj } from "@storybook/react-vite";
import { CircleAlert, Info, TriangleAlert } from "lucide-react";
import type { ComponentProps } from "react";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";

type Variant = NonNullable<ComponentProps<typeof Alert>["variant"]>;

// A record, not an array, so a variant added to alert.tsx fails typecheck until it is listed here.
const VARIANTS = {
  default: Info,
  warning: TriangleAlert,
  destructive: CircleAlert,
} satisfies Record<Variant, unknown>;

const meta = {
  component: Alert,
} satisfies Meta<typeof Alert>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Variants: Story = {
  render: () => (
    <div className="flex flex-col gap-3">
      {(Object.entries(VARIANTS) as [Variant, typeof Info][]).map(([variant, Icon]) => (
        <Alert key={variant} variant={variant}>
          <Icon aria-hidden />
          <AlertTitle>{variant}</AlertTitle>
          <AlertDescription>A description that is long enough to wrap onto a second line.</AlertDescription>
        </Alert>
      ))}
    </div>
  ),
};
