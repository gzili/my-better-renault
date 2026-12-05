// Correctness only; formatting is Prettier's job.
import js from "@eslint/js";
import jsxA11y from "eslint-plugin-jsx-a11y";
import reactHooks from "eslint-plugin-react-hooks";
import storybook from "eslint-plugin-storybook";
import { defineConfig, globalIgnores } from "eslint/config";
import globals from "globals";
import tseslint from "typescript-eslint";

// Tailwind colour utilities with a raw palette colour (e.g. `bg-zinc-900`, `hover:text-white`).
const RAW_PALETTE_CLASS =
  "/(^|\\s|:)!?(bg|text|border|ring|outline|fill|stroke|from|via|to|divide|placeholder|decoration|shadow|accent|caret)-(slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|black|white)(\\W|$)/";
const RAW_PALETTE_MESSAGE =
  "Use semantic tokens (bg-background, text-muted-foreground, border-border, …), not raw palette colours; they keep a future light mode cheap.";
const TEST_ID_QUERY = "/^(get|query|find)(All)?ByTestId$/";
const TEST_ID_MESSAGE =
  "Query by role and accessible name (getByRole('button', { name: 'Start' })), not by test id.";

export default defineConfig([
  globalIgnores(["dist", "coverage", "storybook-static", "src/api/schema.d.ts", "!.storybook"]),
  {
    files: ["**/*.{ts,tsx}"],
    extends: [
      js.configs.recommended,
      tseslint.configs.strictTypeChecked,
      reactHooks.configs.flat.recommended,
      jsxA11y.flatConfigs.recommended,
    ],
    languageOptions: {
      globals: globals.browser,
      parserOptions: {
        projectService: true,
        tsconfigRootDir: import.meta.dirname,
      },
    },
    rules: {
      "@typescript-eslint/no-non-null-assertion": "error",
      "@typescript-eslint/no-explicit-any": "error",
      "@typescript-eslint/restrict-template-expressions": ["error", { allowNumber: true }],
      "no-restricted-imports": [
        "error",
        { patterns: [{ group: ["../*", "./*"], message: "Use the @/ alias instead of relative imports." }] },
      ],
      "no-restricted-syntax": [
        "error",
        { selector: `Literal[value=${RAW_PALETTE_CLASS}]`, message: RAW_PALETTE_MESSAGE },
        { selector: `TemplateElement[value.raw=${RAW_PALETTE_CLASS}]`, message: RAW_PALETTE_MESSAGE },
        { selector: `CallExpression[callee.property.name=${TEST_ID_QUERY}]`, message: TEST_ID_MESSAGE },
        { selector: `CallExpression[callee.name=${TEST_ID_QUERY}]`, message: TEST_ID_MESSAGE },
      ],
    },
  },
  storybook.configs["flat/recommended"],
  {
    files: ["src/components/ui/**"],
    rules: {
      // shadcn-generated code imports `cn` directly and may use relative paths.
      "no-restricted-imports": "off",
    },
  },
]);
