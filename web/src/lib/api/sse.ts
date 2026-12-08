// Server-Sent Events over fetch, so the request can carry the Authorization header
// (the browser's EventSource can't, and a token in the URL would end up in proxy logs).

export type StreamStatus = 'connecting' | 'open' | 'reconnecting' | 'closed';

export interface StreamOptions {
	token: string | null;
	onEvent: (event: string, data: string) => void;
	onStatus?: (status: StreamStatus) => void;
	/** Called for 4xx answers; the stream then stops retrying. */
	onRefused?: (status: number) => void;
}

const BACKOFF_MS = [1000, 2000, 4000, 8000];

/** Opens a stream that reconnects with backoff until the returned function is called. */
export function openStream(url: string, opts: StreamOptions): () => void {
	const controller = new AbortController();
	let attempt = 0;
	let stopped = false;

	const run = async () => {
		while (!stopped) {
			opts.onStatus?.(attempt === 0 ? 'connecting' : 'reconnecting');
			try {
				const res = await fetch(url, {
					headers: opts.token ? { authorization: `Bearer ${opts.token}`, accept: 'text/event-stream' } : {},
					signal: controller.signal,
					cache: 'no-store'
				});
				if (res.status >= 400 && res.status < 500) {
					opts.onRefused?.(res.status);
					stopped = true;
					break;
				}
				if (!res.ok || !res.body) throw new Error(`stream ${res.status}`);
				attempt = 0;
				opts.onStatus?.('open');
				await read(res.body, opts.onEvent);
			} catch {
				if (stopped || controller.signal.aborted) break;
			}
			if (stopped) break;
			// The server closed the stream (for example the room ended) or the network dropped: retry.
			opts.onStatus?.('reconnecting');
			await new Promise((r) => setTimeout(r, BACKOFF_MS[Math.min(attempt++, BACKOFF_MS.length - 1)]));
		}
		opts.onStatus?.('closed');
	};
	run();

	return () => {
		stopped = true;
		controller.abort();
	};
}

async function read(body: ReadableStream<Uint8Array>, onEvent: (e: string, d: string) => void) {
	const reader = body.getReader();
	const decoder = new TextDecoder();
	let buffer = '';
	let event = 'message';
	let data: string[] = [];
	for (;;) {
		const { value, done } = await reader.read();
		if (done) return;
		buffer += decoder.decode(value, { stream: true });
		let nl: number;
		while ((nl = buffer.indexOf('\n')) >= 0) {
			const line = buffer.slice(0, nl).replace(/\r$/, '');
			buffer = buffer.slice(nl + 1);
			if (line === '') {
				if (data.length) onEvent(event, data.join('\n'));
				event = 'message';
				data = [];
			} else if (line.startsWith(':')) {
				// comment / ping
			} else if (line.startsWith('event:')) {
				event = line.slice(6).trim();
			} else if (line.startsWith('data:')) {
				data.push(line.slice(5).replace(/^ /, ''));
			}
		}
	}
}
