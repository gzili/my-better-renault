import type { Meta, StoryObj } from "@storybook/react-vite";

import { Button } from "@/components/ui/button";
import {
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
} from "@/components/ui/drawer";

const meta = {
  component: Drawer,
} satisfies Meta<typeof Drawer>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Open: Story = {
  render: () => (
    <Drawer open>
      <DrawerContent>
        <DrawerHeader>
          <DrawerTitle>Title</DrawerTitle>
          <DrawerDescription>A description that is long enough to wrap onto a second line.</DrawerDescription>
        </DrawerHeader>
        <DrawerFooter>
          <Button>Primary</Button>
          <Button variant="outline">Secondary</Button>
        </DrawerFooter>
      </DrawerContent>
    </Drawer>
  ),
};
