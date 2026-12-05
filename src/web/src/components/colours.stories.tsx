import type { Meta, StoryObj } from "@storybook/react-vite";

// Token names are read from the loaded `.dark` rule, so this story cannot drift from index.css.
function collectDarkTokens(rules: CSSRuleList, names: Set<string>) {
  for (const rule of Array.from(rules)) {
    if (rule instanceof CSSStyleRule && rule.selectorText === ".dark") {
      for (const property of Array.from(rule.style)) {
        if (property.startsWith("--") && property !== "--radius") names.add(property);
      }
    } else if (rule instanceof CSSGroupingRule) {
      collectDarkTokens(rule.cssRules, names);
    }
  }
}

function readColourTokens(): string[] {
  const names = new Set<string>();
  for (const sheet of Array.from(document.styleSheets)) {
    collectDarkTokens(sheet.cssRules, names);
  }
  return [...names];
}

function Colours() {
  const tokens = readColourTokens();
  const surfaces = tokens.filter((name) => !name.endsWith("-foreground"));
  return (
    <ul className="flex flex-col gap-2">
      {surfaces.map((name) => {
        const pair = name === "--background" ? "--foreground" : `${name}-foreground`;
        const foreground = tokens.includes(pair) ? pair : undefined;
        return (
          <li key={name} className="flex items-center gap-3">
            <div
              className="flex size-12 shrink-0 items-center justify-center rounded-md border"
              style={{
                background: `var(${name})`,
                color: foreground ? `var(${foreground})` : undefined,
              }}
            >
              {foreground ? "Aa" : null}
            </div>
            <div className="flex flex-col text-sm">
              <code>{name}</code>
              {foreground ? <code>{foreground}</code> : null}
            </div>
          </li>
        );
      })}
    </ul>
  );
}

const meta = {
  title: "Foundations/Colours",
  component: Colours,
} satisfies Meta<typeof Colours>;

export default meta;

export const SemanticTokens: StoryObj<typeof meta> = {};
