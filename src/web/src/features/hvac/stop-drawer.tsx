import { Square } from "lucide-react";

import { Button } from "@/components/ui/button";
import {
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
} from "@/components/ui/drawer";

export interface StopDrawerProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onStop: () => void;
}

export function StopDrawer({ open, onOpenChange, onStop }: StopDrawerProps) {
  return (
    <Drawer open={open} onOpenChange={onOpenChange}>
      <DrawerContent className="mx-auto max-w-[480px]">
        <DrawerHeader>
          <DrawerTitle className="text-lg">Stop climate control?</DrawerTitle>
          <DrawerDescription>The car stops heating or cooling the cabin.</DrawerDescription>
        </DrawerHeader>
        {/* Primary, not destructive: stopping loses nothing. Same order as the Start drawer. */}
        <DrawerFooter>
          <DrawerClose asChild>
            <Button className="h-11 text-base" onClick={onStop}>
              <Square aria-hidden className="size-5" />
              Stop
            </Button>
          </DrawerClose>
          <DrawerClose asChild>
            <Button variant="outline" className="h-11 text-base">
              Cancel
            </Button>
          </DrawerClose>
        </DrawerFooter>
      </DrawerContent>
    </Drawer>
  );
}
