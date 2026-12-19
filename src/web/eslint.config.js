// Correctness only; formatting is Prettier's job.
import js from "@eslint/js";
import checkFile from "eslint-plugin-check-file";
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
const DEFAULT_EXPORT_MESSAGE =
  "Use a named export; default exports are only for files a tool loads (stories, .storybook, *.config.ts).";
const INLINE_SVG_MESSAGE =
  "Use a lucide-react icon instead of inline <svg>; if none fits, ask before adding a custom one (createLucideIcon, in src/components/icons/).";
const FETCH_MESSAGE =
  "Call the API through `api` (src/api/client.ts) wrapped in unwrap(), never fetch directly.";

// ESLint replaces a rule's options per config block instead of merging them, so the
// exemption blocks below rebuild the list from these parts.
const baseRestrictedSyntax = [
  { selector: `Literal[value=${RAW_PALETTE_CLASS}]`, message: RAW_PALETTE_MESSAGE },
  { selector: `TemplateElement[value.raw=${RAW_PALETTE_CLASS}]`, message: RAW_PALETTE_MESSAGE },
  { selector: `CallExpression[callee.property.name=${TEST_ID_QUERY}]`, message: TEST_ID_MESSAGE },
  { selector: `CallExpression[callee.name=${TEST_ID_QUERY}]`, message: TEST_ID_MESSAGE },
];
const noDefaultExport = [
  { selector: "ExportDefaultDeclaration", message: DEFAULT_EXPORT_MESSAGE },
  { selector: "ExportSpecifier[exported.name='default']", message: DEFAULT_EXPORT_MESSAGE },
];
const noInlineSvg = [{ selector: "JSXOpeningElement[name.name='svg']", message: INLINE_SVG_MESSAGE }];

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
      "@typescript-eslint/switch-exhaustiveness-check": "error",
      "no-restricted-imports": [
        "error",
        { patterns: [{ group: ["../*", "./*"], message: "Use the @/ alias instead of relative imports." }] },
      ],
      "no-restricted-globals": ["error", { name: "fetch", message: FETCH_MESSAGE }],
      "no-restricted-properties": [
        "error",
        { object: "globalThis", property: "fetch", message: FETCH_MESSAGE },
        { object: "window", property: "fetch", message: FETCH_MESSAGE },
      ],
      "no-restricted-syntax": ["error", ...baseRestrictedSyntax, ...noDefaultExport, ...noInlineSvg],
    },
  },
  {
    files: ["src/**/*.{ts,tsx}", ".storybook/**/*.{ts,tsx}"],
    plugins: { "check-file": checkFile },
    rules: {
      // Lowercase-only names: development is on Windows (case-insensitive), CI on Linux
      // (case-sensitive), so a case-only rename can pass locally and break CI.
      "check-file/filename-naming-convention": [
        "error",
        { "**/*.{ts,tsx}": "KEBAB_CASE" },
        { ignoreMiddleExtensions: true },
      ],
      "check-file/folder-naming-convention": ["error", { "src/**/": "KEBAB_CASE" }],
      "check-file/no-index": [
        "error",
        { errorMessage: "No barrel files: name the file after what it defines and import from it directly." },
      ],
    },
  },
  storybook.configs["flat/recommended"],
  {
    files: ["src/components/ui/**"],
    rules: {
      // shadcn-generated code imports `cn` directly and may use relative paths.
      "no-restricted-imports": "off",
      "no-restricted-syntax": ["error", ...baseRestrictedSyntax, ...noDefaultExport],
    },
  },
  {
    files: ["**/*.stories.tsx", ".storybook/**", "*.config.ts"],
    rules: {
      "no-restricted-syntax": ["error", ...baseRestrictedSyntax, ...noInlineSvg],
    },
  },
  {
    files: ["eslint.config.js"],
    extends: [js.configs.recommended],
    languageOptions: { globals: globals.node },
  },
]);
