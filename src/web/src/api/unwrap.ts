import { ApiError, isApiErrorCode } from "@/api/api-error";

type FetchResult<T> =
  { data: T; error?: never; response: Response } | { data?: never; error: unknown; response: Response };

/**
 * Turns an openapi-fetch result into data or a thrown `ApiError`, so TanStack Query sees failures.
 * Network failures (fetch rejecting) propagate unchanged.
 */
export async function unwrap<T>(request: Promise<FetchResult<T>>): Promise<T> {
  const result = await request;
  if (result.error === undefined && result.response.ok) {
    return result.data as T;
  }

  const body: unknown = result.error;
  const code =
    typeof body === "object" && body !== null && "code" in body && isApiErrorCode(body.code)
      ? body.code
      : "unknown";
  const title =
    typeof body === "object" && body !== null && "title" in body && typeof body.title === "string"
      ? body.title
      : undefined;

  throw new ApiError(result.response.status, code, title);
}
