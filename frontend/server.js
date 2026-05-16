import { createServer } from "node:http";
import { readFile } from "node:fs/promises";
import { extname, join, normalize } from "node:path";
import { fileURLToPath } from "node:url";

const port = Number(process.env.PORT ?? 3000);
const backendUrl = new URL(process.env.BACKEND_URL ?? "http://127.0.0.1:5205");
const root = fileURLToPath(new URL("public/", import.meta.url));

const contentTypes = {
  ".html": "text/html; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml"
};

createServer(async (request, response) => {
  try {
    const url = new URL(request.url ?? "/", `http://${request.headers.host}`);

    if (url.pathname.startsWith("/api/")) {
      await proxyToBackend(request, response, url);
      return;
    }

    await serveStatic(url, response);
  } catch (error) {
    response.writeHead(500, { "Content-Type": "text/plain; charset=utf-8" });
    response.end(error instanceof Error ? error.message : "Server error");
  }
}).listen(port, () => {
  console.log(`Frontend: http://localhost:${port}`);
  console.log(`Backend proxy: ${backendUrl.origin}`);
});

async function proxyToBackend(request, response, url) {
  const target = new URL(url.pathname + url.search, backendUrl);
  const headers = new Headers();
  const forwardedHeaders = new Set(["accept", "authorization", "content-type"]);

  for (const [key, value] of Object.entries(request.headers)) {
    if (value !== undefined && forwardedHeaders.has(key.toLowerCase())) {
      headers.set(key, Array.isArray(value) ? value.join(",") : value);
    }
  }

  const backendResponse = await fetch(target, {
    method: request.method,
    headers,
    body: request.method === "GET" || request.method === "HEAD" ? undefined : await readRequestBody(request)
  });

  response.writeHead(backendResponse.status, Object.fromEntries(backendResponse.headers));

  if (backendResponse.body) {
    for await (const chunk of backendResponse.body) {
      response.write(chunk);
    }
  }

  response.end();
}

async function readRequestBody(request) {
  const chunks = [];

  for await (const chunk of request) {
    chunks.push(Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk));
  }

  return Buffer.concat(chunks);
}

async function serveStatic(url, response) {
  const requestPath = url.pathname === "/" ? "/index.html" : url.pathname;
  const filePath = normalize(join(root, requestPath));

  if (!filePath.startsWith(root)) {
    response.writeHead(403);
    response.end();
    return;
  }

  try {
    const file = await readFile(filePath);
    response.writeHead(200, {
      "Content-Type": contentTypes[extname(filePath)] ?? "application/octet-stream"
    });
    response.end(file);
  } catch {
    const fallback = await readFile(join(root, "index.html"));
    response.writeHead(200, { "Content-Type": contentTypes[".html"] });
    response.end(fallback);
  }
}
