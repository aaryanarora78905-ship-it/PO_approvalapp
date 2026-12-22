const TRANSIENT_GATEWAY_STATUSES = new Set([502, 503, 504]);
const DEFAULT_RETRY_DELAYS_MS = [1500, 3000, 5000];

const HTML_BODY_RE = /<!doctype\s+html|<html[\s>]|<head[\s>]|<title>|<body[\s>]/i;
const HTML_TITLE_STATUS_RE = /<title>\s*(50[234])\b/i;

export function isHtmlResponse(body?: string | null): boolean {
  if (!body) return false;
  return HTML_BODY_RE.test(body.slice(0, 512));
}

export function formatApiError(
  status: number,
  body?: string | null,
  fallback?: string,
): string {
  const raw = (body ?? "").trim();

  if (TRANSIENT_GATEWAY_STATUSES.has(status)) {
    return `Server is waking up or restarting (${status}). Please try again in a few seconds.`;
  }

  if (isHtmlResponse(raw)) {
    const titleMatch = raw.match(HTML_TITLE_STATUS_RE);
    if (titleMatch) {
      return `Server is waking up or restarting (${titleMatch[1]}). Please try again in a few seconds.`;
    }
    return fallback || (status ? `Request failed (HTTP ${status}). Please try again.` : "Server returned an unexpected response. Please try again.");
  }

  if (raw) {
    try {
      const parsed = JSON.parse(raw);
      const msg =
        (typeof parsed?.message === "string" && parsed.message.trim()) ||
        (typeof parsed?.error === "string" && parsed.error.trim()) ||
        (typeof parsed?.title === "string" && parsed.title.trim());
      if (msg) {
        return isHtmlResponse(msg)
          ? fallback || `Request failed (HTTP ${status || "error"}). Please try again.`
          : msg;
      }
    } catch {
      // Plain-text body — fall through to sanitized snippet.
    }

    const snippet = raw.replace(/\s+/g, " ").trim().slice(0, 240);
    if (snippet) return snippet;
  }

  return fallback || (status ? `Request failed (HTTP ${status})` : "Request failed");
}

function sleep(ms: number, signal?: AbortSignal | null): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(signal.reason ?? new DOMException("Aborted", "AbortError"));
      return;
    }
    const timer = setTimeout(() => {
      signal?.removeEventListener("abort", onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(signal?.reason ?? new DOMException("Aborted", "AbortError"));
    };
    signal?.addEventListener("abort", onAbort, { once: true });
  });
}

function isSafeRetryMethod(input: RequestInfo | URL, init?: RequestInit): boolean {
  const method = (
    init?.method ??
    (typeof Request !== "undefined" && input instanceof Request ? input.method : "GET")
  ).toUpperCase();
  return method === "GET" || method === "HEAD";
}

export interface ApiFetchOptions extends RequestInit {
  /** Number of retry attempts for transient 502/503/504 errors on safe GET/HEAD requests (default: 3). */
  retries?: number;
  /** Backoff delays in ms between retries (default: [1500, 3000, 5000]). */
  retryDelaysMs?: number[];
}

/**
 * Wrapper around `fetch` that automatically retries safe `GET`/`HEAD` requests
 * on transient gateway errors (502, 503, 504) with backoff so Render cold-starts
 * or brief redeploys recover seamlessly.
 */
export async function apiFetch(
  input: RequestInfo | URL,
  options?: ApiFetchOptions,
): Promise<Response> {
  const { retries, retryDelaysMs, ...init } = options ?? {};
  const canRetry = isSafeRetryMethod(input, init);
  const delays = retryDelaysMs ?? DEFAULT_RETRY_DELAYS_MS;
  const maxRetries = canRetry ? (retries ?? delays.length) : 0;

  let lastResponse: Response | null = null;

  for (let attempt = 0; attempt <= maxRetries; attempt++) {
    try {
      const res = await fetch(input, init);
      if (!canRetry || !TRANSIENT_GATEWAY_STATUSES.has(res.status) || attempt === maxRetries) {
        return res;
      }
      lastResponse = res;
      // Drain body to free the underlying connection before retrying.
      res.body?.cancel?.().catch(() => {});
    } catch (err: any) {
      if (init.signal?.aborted || err?.name === "AbortError" || !canRetry || attempt === maxRetries) {
        throw err;
      }
    }

    const delayMs = delays[Math.min(attempt, delays.length - 1)] ?? 1500;
    await sleep(delayMs, init.signal);
  }

  return lastResponse!;
}

/**
 * Reads a JSON response body safely. If the server returns HTML (e.g. a Render 502 page)
 * or another non-JSON error payload, throws a clean user-friendly Error via `formatApiError`.
 */
export async function readApiJson<T = any>(
  res: Response,
  fallbackMessage?: string,
): Promise<T> {
  const text = await res.text();
  if (!text) {
    if (!res.ok) {
      throw new Error(formatApiError(res.status, "", fallbackMessage));
    }
    return {} as T;
  }

  if (isHtmlResponse(text)) {
    throw new Error(formatApiError(res.status, text, fallbackMessage));
  }

  try {
    return JSON.parse(text) as T;
  } catch {
    throw new Error(formatApiError(res.status, text, fallbackMessage));
  }
}
