import type { Meta, StoryObj } from "@storybook/react-vite";
import { Power } from "lucide-react";
import type { ComponentProps } from "react";

import { Button } from "@/components/ui/button";

type Variant = NonNullable<ComponentProps<typeof Button>["variant"]>;
type Size = NonNullable<ComponentProps<typeof Button>["size"]>;

// Records, not arrays, so a variant or size added to button.tsx fails typecheck until it is listed here.
const VARIANTS = Object.keys({
  default: null,
  outline: null,
  secondary: null,
  ghost: null,
  destructive: null,
  link: null,
} satisfies Record<Variant, null>) as Variant[];
const TEXT_SIZES = Object.keys({ xs: null, sm: null, default: null, lg: null } satisfies Record<
  Exclude<Size, `icon${string}`>,
  null
>) as Size[];
const ICON_SIZES = Object.keys({
  "icon-xs": null,
  "icon-sm": null,
  icon: null,
  "icon-lg": null,
} satisfies Record<Extract<Size, `icon${string}`>, null>) as Size[];

const meta = {
  component: Button,
  args: { children: "Button" },
} satisfies Meta<typeof Button>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Playground: Story = {};

export const Variants: Story = {
  render: () => (
    <div className="flex flex-col gap-6">
      {VARIANTS.map((variant) => (
        <section key={variant} className="flex flex-col gap-2">
          <h2 className="text-sm font-medium">{variant}</h2>
          <div className="flex flex-wrap items-center gap-2">
            {TEXT_SIZES.map((size) => (
              <Button key={size} variant={variant} size={size}>
                {size}
              </Button>
            ))}
            {ICON_SIZES.map((size) => (
              <Button key={size} variant={variant} size={size} aria-label={`${variant} ${size}`}>
                <Power aria-hidden />
              </Button>
            ))}
            <Button variant={variant} disabled>
              disabled
            </Button>
          </div>
        </section>
      ))}
    </div>
  ),
};
