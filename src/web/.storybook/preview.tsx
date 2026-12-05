import type { Preview } from "@storybook/react-vite";
import { MINIMAL_VIEWPORTS } from "storybook/viewport";

import { PageColumn } from "@/components/page-column";

import "@/index.css";

// Mirrors index.html: the app is dark-only.
document.documentElement.classList.add("dark");
document.documentElement.style.colorScheme = "dark";

const preview: Preview = {
  parameters: {
    // PageColumn provides the app's own spacing.
    layout: "fullscreen",
    viewport: {
      options: {
        phone: { name: "Phone", styles: { width: "375px", height: "812px" }, type: "mobile" },
        ...MINIMAL_VIEWPORTS,
      },
    },
  },
  initialGlobals: {
    viewport: { value: "phone", isRotated: false },
  },
  decorators: [
    (Story, { parameters }) =>
      parameters.pageColumn === false ? (
        <Story />
      ) : (
        <PageColumn>
          <Story />
        </PageColumn>
      ),
  ],
};

export default preview;
