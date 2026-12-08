import { goto } from '$app/navigation';
import { auth } from '$lib/state.svelte';
import type { ApiError } from './types';

export class ApiFailure extends Error {
	constructor(
		readonly status: number,
		readonly code: string,
		message: string
	) {
		super(message);
	}
}

async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
	const headers: Record<string, string> = {};
	if (body !== undefined) headers['content-type'] = 'application/json';
	if (auth.token) headers.authorization = `Bearer ${auth.token}`;

	let res: Response;
	try {
		res = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
	} catch {
		throw new ApiFailure(0, 'network', 'Can’t reach the server. Check your connection and try again.');
	}

	if (res.status === 401 && auth.token) {
		auth.logout();
		await goto('/login');
		throw new ApiFailure(401, 'session_expired', 'Your session ended. Log in again.');
	}
	if (!res.ok) {
		let err: ApiError | null = null;
		try {
			err = await res.json();
		} catch {
			/* not JSON */
		}
		throw new ApiFailure(res.status, err?.code ?? 'error', err?.title ?? `Request failed (${res.status}).`);
	}
	if (res.status === 204) return undefined as T;
	return (await res.json()) as T;
}

export const api = {
	get: <T>(path: string) => request<T>('GET', path),
	post: <T>(path: string, body: unknown = {}) => request<T>('POST', path, body),
	del: <T>(path: string) => request<T>('DELETE', path)
};

export const messageOf = (e: unknown) => (e instanceof Error ? e.message : 'Something went wrong.');
