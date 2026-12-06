const GENERIC_MESSAGE = "Something went wrong. Please try again.";

export class ApiError extends Error {
  status: number;
  userMessage: string;
  /** The ProblemDetails `type` the server answered with, when it gave one. */
  problemType: string | undefined;

  constructor(status: number, userMessage: string, problemType?: string) {
    super(userMessage || `Request failed (${status}).`);
    this.name = "ApiError";
    this.status = status;
    this.userMessage = userMessage;
    this.problemType = problemType;
  }
}

/** The server's problem type for a write whose antiforgery token it refused (missing, or from an earlier session). */
export const ANTIFORGERY_PROBLEM = "urn:my-groceries:antiforgery";

/** The server refused the antiforgery token, not what was sent: a fresh token may well succeed. */
export const isAntiforgeryRejection = (error: unknown): boolean =>
  error instanceof ApiError && error.problemType === ANTIFORGERY_PROBLEM;

const UNREACHABLE_MESSAGE = "The server can't be reached. Check your connection and try again.";

/**
 * The request never got an answer from the app: no network (fetch failed) or the server is off behind its proxy
 * (502, 503, 504). Never a reason to sign in again; reads fall back to the offline copy.
 */
export class ServerUnreachableError extends Error {
  constructor(cause?: unknown) {
    super(UNREACHABLE_MESSAGE, { cause });
    this.name = "ServerUnreachableError";
  }
}

export const isServerUnreachable = (error: unknown): error is ServerUnreachableError => error instanceof ServerUnreachableError;

const PROXY_WITHOUT_SERVER = new Set([502, 503, 504]);

/** `fetch`, with a request that gets no answer from the app turned into a ServerUnreachableError. */
async function send(input: string, init: RequestInit): Promise<Response> {
  let res: Response;
  try {
    res = await fetch(input, init);
  } catch (e) {
    // fetch rejects (a TypeError) only when no response arrived at all.
    throw new ServerUnreachableError(e);
  }
  if (PROXY_WITHOUT_SERVER.has(res.status)) throw new ServerUnreachableError();
  return res;
}

/** A 401 means the sign-in redirect is already in flight: render as still loading, not as an error. */
export function isAuthRedirect(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401;
}

export function redirectToLogin(): void {
  const returnUrl = window.location.pathname + window.location.search;
  window.location.assign("/Account/Login?ReturnUrl=" + encodeURIComponent(returnUrl));
}

let csrfToken: string | undefined;

export async function getCsrfToken(): Promise<string> {
  if (csrfToken) return csrfToken;
  const res = await send("/api/antiforgery/token", { credentials: "same-origin" });
  if (res.status === 401) {
    redirectToLogin();
    throw new ApiError(401, "");
  }
  if (!res.ok) throw new ApiError(res.status, GENERIC_MESSAGE);
  csrfToken = ((await res.json()) as { token: string }).token;
  return csrfToken;
}

// 400, 409 and 429 bodies are ProblemDetails (detail ?? title) or a bare JSON string: shown verbatim.
// Anything else is logged and replaced with a generic message. A ProblemDetails `type` is kept.
async function errorFrom(res: Response): Promise<ApiError> {
  let payload: unknown;
  try {
    payload = await res.json();
  } catch {
    /* non-JSON body */
  }
  const p = payload && typeof payload === "object" ? (payload as { detail?: unknown; title?: unknown; type?: unknown }) : {};
  const type = typeof p.type === "string" ? p.type : undefined;
  if (res.status === 400 || res.status === 409 || res.status === 429) {
    if (typeof payload === "string" && payload) return new ApiError(res.status, payload);
    const text = p.detail || p.title;
    if (typeof text === "string" && text) return new ApiError(res.status, text, type);
  }
  console.error(`API request failed (${res.status})`, payload);
  return new ApiError(res.status, GENERIC_MESSAGE, type);
}

/**
 * How long a read waits for the server before giving up as unreachable: on a weak in-store signal, the offline
 * copy answers instead of the screen hanging.
 */
export const READ_TIMEOUT_MS = 5000;

/** `body` is sent as JSON, except a FormData, which is sent as a multipart form (a file upload). */
type ApiOptions = { method?: "GET" | "POST" | "PUT" | "DELETE"; body?: unknown; timeoutMs?: number };

/**
 * Calls the JSON API under /api. Writes carry the antiforgery token; one the server refuses (from an earlier
 * session) is dropped and the write is sent once more with a fresh one. A 401 sends the browser to sign in. With
 * `timeoutMs`, a call with no full answer by then is abandoned as a ServerUnreachableError.
 */
export async function api<T>(path: string, opts: ApiOptions = {}): Promise<T> {
  try {
    return await request<T>(path, opts);
  } catch (e) {
    // The server refused the write before acting on it: sending it again is safe.
    if (!isAntiforgeryRejection(e)) throw e;
    return await request<T>(path, opts);
  }
}

async function request<T>(path: string, opts: ApiOptions): Promise<T> {
  const method = opts.method ?? "GET";
  const headers: Record<string, string> = { Accept: "application/json" };
  const init: RequestInit = { method, credentials: "same-origin", headers };
  if (opts.body instanceof FormData) {
    // The browser sets the multipart Content-Type, with its boundary.
    init.body = opts.body;
  } else if (opts.body !== undefined) {
    headers["Content-Type"] = "application/json";
    init.body = JSON.stringify(opts.body);
  }
  // Every write carries the antiforgery token, including bodyless DELETE/POST.
  if (method !== "GET") headers["X-CSRF-TOKEN"] = await getCsrfToken();

  const controller = opts.timeoutMs === undefined ? undefined : new AbortController();
  const timer = controller && setTimeout(() => controller.abort(), opts.timeoutMs);
  init.signal = controller?.signal;
  try {
    const res = await send("/api" + path, init);
    if (res.status === 401) {
      redirectToLogin();
      throw new ApiError(401, "");
    }
    if (!res.ok) {
      const error = await errorFrom(res);
      // Never keep a token the server refused: the next write fetches a fresh one.
      if (isAntiforgeryRejection(error)) csrfToken = undefined;
      throw error;
    }
    if (res.status === 204) return undefined as T;
    const text = await res.text();
    return (text ? JSON.parse(text) : undefined) as T;
  } catch (e) {
    // Timed out while the body was still arriving.
    if (controller?.signal.aborted && !isServerUnreachable(e)) throw new ServerUnreachableError(e);
    throw e;
  } finally {
    clearTimeout(timer);
  }
}

/** A GET that gives up after READ_TIMEOUT_MS, so that a weak signal falls back to the offline copy. */
export const readFromServer = <T>(path: string) => api<T>(path, { timeoutMs: READ_TIMEOUT_MS });

/** The text to show a user for a failed call: the server's explanation when it gave one, else a generic line. */
export function errorText(error: unknown): string {
  if (isServerUnreachable(error)) return UNREACHABLE_MESSAGE;
  return error instanceof ApiError && error.userMessage ? error.userMessage : GENERIC_MESSAGE;
}
