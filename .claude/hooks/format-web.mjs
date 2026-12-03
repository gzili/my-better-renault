// PostToolUse hook: formats a file edited by Claude Code with Prettier when it lives in src/web.
// Reads the hook payload (JSON) from stdin. Never fails the tool call.
import { spawnSync } from "node:child_process";
import path from "node:path";

const chunks = [];
for await (const chunk of process.stdin) chunks.push(chunk);

try {
  const payload = JSON.parse(Buffer.concat(chunks).toString("utf8"));
  const filePath = payload?.tool_input?.file_path;
  const projectDir = process.env.CLAUDE_PROJECT_DIR ?? payload?.cwd;
  if (typeof filePath === "string" && typeof projectDir === "string") {
    const webDir = path.resolve(projectDir, "src", "web");
    const relative = path.relative(webDir, path.resolve(filePath));
    if (relative && !relative.startsWith("..") && !path.isAbsolute(relative)) {
      const prettierCli = path.join(webDir, "node_modules", "prettier", "bin", "prettier.cjs");
      spawnSync(process.execPath, [prettierCli, "--write", "--ignore-unknown", relative], {
        cwd: webDir,
        stdio: "ignore",
      });
    }
  }
} catch {
  // Formatting is best-effort; check.ps1 enforces it.
}
