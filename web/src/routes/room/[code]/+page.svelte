<script lang="ts">
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { api, ApiFailure, messageOf } from '$lib/api/client';
	import { openStream, type StreamStatus } from '$lib/api/sse';
	import type { AiModel, MoveEvent, RoomSnapshot } from '$lib/api/types';
	import GameBoard from '$lib/components/GameBoard.svelte';
	import MoveList from '$lib/components/MoveList.svelte';
	import PlayerChips from '$lib/components/PlayerChips.svelte';
	import { coord } from '$lib/engine/geometry';
	import { Game, type Move } from '$lib/engine/game';
	import { PLAYER_NAMES, auth, statsVersion } from '$lib/state.svelte';

	const code = $derived(page.params.code!.toUpperCase());
	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;

	let phase = $state<'loading' | 'join' | 'missing' | 'room'>('loading');
	let snapshot = $state<RoomSnapshot | null>(null);
	let game = $state<Game | null>(null);
	let tick = $state(0);
	let stream = $state<StreamStatus>('connecting');
	let error = $state<string | null>(null);
	let pending = $state(false);
	let joinPassword = $state('');
	let joinNeedsPassword = $state(false);
	let bots = $state<AiModel[]>([]);
	let stopStream: (() => void) | null = null;

	const mySeat = $derived(snapshot?.seats.findIndex((s) => s.userId === auth.user?.id) ?? -1);
	const isCreator = $derived(snapshot?.createdBy === auth.user?.id);
	const live = $derived(snapshot && ['waiting', 'playing', 'adjourned'].includes(snapshot.state));
	const myTurn = $derived(snapshot?.state === 'playing' && snapshot.turnSeat === mySeat && mySeat >= 0);
	const moveList = $derived.by(() => {
		void tick;
		return game ? [...game.moves] : [];
	});
	const humans = $derived(snapshot?.seats.filter((s) => !s.botId) ?? []);

	function rebuild(s: RoomSnapshot) {
		snapshot = s;
		game = Game.replay(
			s.variant,
			s.moves.map((m) => ({ pane: m.pane, cell: m.cell }))
		);
		tick++;
	}

	async function load() {
		try {
			const s = await api.get<RoomSnapshot>(`/api/rooms/${code}`);
			rebuild(s);
			phase = 'room';
			if (['waiting', 'playing', 'adjourned'].includes(s.state) && !stopStream) connect();
		} catch (err) {
			if (err instanceof ApiFailure && err.code === 'not_seated') phase = 'join';
			else if (err instanceof ApiFailure && err.status === 404) phase = 'missing';
			else error = messageOf(err);
		}
	}

	function connect() {
		stopStream = openStream(`/api/rooms/${code}/events`, {
			token: auth.token,
			onStatus: (s) => (stream = s),
			onRefused: () => load(),
			onEvent: (event, data) => {
				if (event === 'move') {
					const e: MoveEvent = JSON.parse(data);
					if (game && snapshot && e.move.n === game.moves.length + 1) {
						game.apply({ pane: e.move.pane, cell: e.move.cell });
						snapshot.moves.push(e.move);
						snapshot.turnSeat = e.turnSeat;
						tick++;
					} else {
						load();
					}
					pending = false;
					return;
				}
				const s: RoomSnapshot = JSON.parse(data);
				rebuild(s);
				if (event === 'ended') statsVersion.bump();
			}
		});
	}

	onMount(() => {
		load();
		api.get<AiModel[]>('/api/ai/models').then((m) => (bots = m)).catch(() => {});
		return () => stopStream?.();
	});

	async function act(fn: () => Promise<unknown>) {
		error = null;
		try {
			await fn();
		} catch (err) {
			error = messageOf(err);
		}
	}

	async function play(m: Move) {
		if (!game || !myTurn || pending) return;
		pending = true;
		const { x, y, z } = coord(m.cell);
		try {
			await api.post(`/api/rooms/${code}/moves`, { pane: m.pane, x, y, z, moveNumber: game.moves.length + 1 });
		} catch (err) {
			pending = false;
			error = messageOf(err);
			if (err instanceof ApiFailure && err.code === 'stale_move') load();
		}
	}

	async function join(e: SubmitEvent) {
		e.preventDefault();
		error = null;
		try {
			await api.post(`/api/rooms/${code}/join`, { password: joinPassword || undefined });
			phase = 'loading';
			await load();
		} catch (err) {
			if (err instanceof ApiFailure && err.code === 'room_password_required') joinNeedsPassword = true;
			error = messageOf(err);
		}
	}

	function leave() {
		const playing = snapshot?.state === 'playing' || snapshot?.state === 'adjourned';
		if (playing && !confirm('Leave this game? It ends as abandoned and you take a loss.')) return;
		act(async () => {
			await api.post(`/api/rooms/${code}/leave`);
			stopStream?.();
			goto('/');
		});
	}

	async function copyCode() {
		try {
			await navigator.clipboard.writeText(code);
		} catch {
			/* clipboard unavailable */
		}
	}

	const resultLines = $derived.by(() => {
		const r = snapshot?.result;
		if (!r || !snapshot) return [];
		const name = (i: number) => `${snapshot!.seats[i]?.name ?? '?'} (${PLAYER_NAMES[i]})`;
		switch (r.outcome) {
			case 'draw':
				return ['The board is full and nobody completed a line. Draw.'];
			case 'abandoned': {
				const leaver = r.seats.findIndex((s) => s.result === 'abandoned');
				return [`${name(leaver)} left the game. It ends as abandoned: they lose and the other two draw.`];
			}
			case 'expired':
				return ['This adjourned game wasn’t resumed within 7 days and closed with no result.'];
			default: {
				const byPlace = [...r.seats].filter((s) => s.placement).sort((a, b) => a.placement! - b.placement!);
				const winner = byPlace[0];
				const lines = [`${name(winner.seat)} wins${r.cleanWin ? '.' : ', sharing the finish.'}`];
				const second = r.seats.find((s) => s.result === 'second');
				if (second) lines.push(`${name(second.seat)} also completed a line and places second.`);
				return lines;
			}
		}
	});

	const statusLine = $derived.by(() => {
		if (!snapshot) return '';
		switch (snapshot.state) {
			case 'waiting':
				return `Waiting for players: ${snapshot.seats.length} of 3 seats taken.`;
			case 'playing':
				if (myTurn) return pending ? 'Placing your mark…' : 'Your turn. Click a square on the grids.';
				return `${snapshot.seats[snapshot.turnSeat ?? 0]?.name} (${PLAYER_NAMES[snapshot.turnSeat ?? 0]}) to move.`;
			case 'adjourned':
				return 'Adjourned. The game continues once all players have it open.';
			default:
				return '';
		}
	});
</script>

<svelte:head><title>{snapshot?.name ?? code} · Cube4</title></svelte:head>

{#if phase === 'loading'}
	<p class="muted">Loading room {code}…</p>
{:else if phase === 'missing'}
	<div class="panel stack">
		<h1>Room {code} doesn’t exist</h1>
		<p class="muted">Check the code, or go back to the lobby to find an open game.</p>
		<a class="button" href="/">Back to the lobby</a>
	</div>
{:else if phase === 'join'}
	<form class="panel stack narrow" onsubmit={join}>
		<h1>Join room {code}</h1>
		{#if joinNeedsPassword}
			<label class="field">Room password <input type="password" bind:value={joinPassword} required /></label>
		{/if}
		{#if error}<p class="error" role="alert">{error}</p>{/if}
		<button class="primary" type="submit">Join game</button>
	</form>
{:else if snapshot && game}
	<div class="room">
		<div class="top">
			<div>
				<h1>{snapshot.name}</h1>
				<p class="muted">
					{VARIANT_NAMES[snapshot.variant]}, room {snapshot.code}{snapshot.rated ? ', rated' : ', not rated'}
					{#if live && stream === 'reconnecting'}<span class="warn"> Reconnecting…</span>{/if}
				</p>
			</div>
			<div class="actions">
				{#if snapshot.state === 'playing' && !snapshot.adjourn}
					<button onclick={() => act(() => api.post(`/api/rooms/${code}/adjourn`))}>Propose adjourning</button>
				{/if}
				{#if live && mySeat >= 0}
					<button class="danger" onclick={leave}>{snapshot.state === 'waiting' ? 'Leave room' : 'Resign'}</button>
				{/if}
			</div>
		</div>

		{#if error}<p class="error" role="alert">{error}</p>{/if}

		{#if snapshot.state === 'waiting'}
			<section class="panel stack">
				<h2>Waiting for players</h2>
				<p>
					Share the code <button class="code" onclick={copyCode} title="Copy the room code">{snapshot.code}</button>
					{snapshot.visibility === 'private' ? 'and the room password.' : 'or wait for someone to join from the lobby.'}
					The game starts when the third seat fills, with seats shuffled.
				</p>
				<ol class="seats">
					{#each [0, 1, 2] as i (i)}
						{@const s = snapshot.seats[i]}
						<li>
							{#if s}
								<strong>{s.name}</strong>
								{#if s.botId}<span class="muted small">bot</span>{/if}
								{#if s.userId === snapshot.createdBy}<span class="muted small">created the room</span>{/if}
								{#if s.botId && isCreator}
									<button class="quiet" onclick={() => act(() => api.del(`/api/rooms/${code}/bots/${i}`))}>Remove</button>
								{/if}
							{:else}
								<span class="muted">Open seat</span>
								{#if isCreator}
									{#each bots.filter((b) => b.variants.includes(snapshot!.variant)) as b (b.id)}
										<button onclick={() => act(() => api.post(`/api/rooms/${code}/bots`, { model: b.id }))}>Add {b.name}</button>
									{/each}
								{/if}
							{/if}
						</li>
					{/each}
				</ol>
				<p class="muted small">Games with a bot are not rated.</p>
			</section>
		{:else}
			<div class="status">
				<PlayerChips
					seats={snapshot.seats.map((s) => ({
						name: s.name,
						status: s.status,
						graceEndsAt: s.graceEndsAt,
						you: s.userId === auth.user?.id
					}))}
					turn={snapshot.state === 'playing' ? (snapshot.turnSeat ?? null) : null}
				/>
				{#if statusLine}<p class="line" class:mine={myTurn}>{statusLine}</p>{/if}
			</div>

			{#if snapshot.adjourn}
				{@const accepted = snapshot.adjourn.accepted}
				<div class="banner panel">
					<p>
						{snapshot.seats.find((s) => s.userId === snapshot!.adjourn!.proposedBy)?.name} proposes adjourning the game.
						{accepted.length} of {humans.length} agree.
					</p>
					<div class="actions">
						{#if !accepted.includes(auth.user!.id)}
							<button class="primary" onclick={() => act(() => api.post(`/api/rooms/${code}/adjourn`))}>Agree</button>
						{/if}
						<button onclick={() => act(() => api.del(`/api/rooms/${code}/adjourn`))}>
							{accepted.includes(auth.user!.id) ? 'Withdraw' : 'Decline'}
						</button>
					</div>
				</div>
			{/if}

			{#if snapshot.result}
				<div class="banner result panel">
					{#each resultLines as l (l)}<p><strong>{l}</strong></p>{/each}
					{#if snapshot.rated}
						<ul class="ratings small">
							{#each snapshot.result.seats as s (s.seat)}
								{#if s.ratingAfter !== undefined && s.ratingBefore !== undefined}
									<li>
										{snapshot.seats[s.seat].name}: {s.ratingBefore.toFixed(1)} → {s.ratingAfter.toFixed(1)}
										({s.ratingAfter - s.ratingBefore >= 0 ? '+' : ''}{(s.ratingAfter - s.ratingBefore).toFixed(1)})
									</li>
								{/if}
							{/each}
						</ul>
					{/if}
					<div class="actions">
						<a class="button" href={`/history/${snapshot.code}`}>Replay the game</a>
						<a class="button primary" href="/">Back to the lobby</a>
					</div>
				</div>
			{/if}

			<GameBoard
				variant={snapshot.variant}
				position={game.position}
				{tick}
				canPlay={myTurn && !pending}
				nextPlayer={mySeat >= 0 ? mySeat : null}
				winningLines={snapshot.result?.winningLines ?? game.result?.lines ?? []}
				lastMove={moveList.at(-1) ?? null}
				onPlay={play}
			/>

			<section class="panel">
				<h2 class="small-h">Moves</h2>
				<MoveList variant={snapshot.variant} moves={moveList} />
			</section>
		{/if}
	</div>
{:else if error}
	<p class="error">{error}</p>
{/if}

<style>
	.room {
		display: grid;
		gap: 1rem;
	}

	.top {
		display: flex;
		flex-wrap: wrap;
		justify-content: space-between;
		align-items: flex-end;
		gap: 1rem;
	}

	.actions {
		display: flex;
		flex-wrap: wrap;
		gap: 0.5rem;
	}

	.stack {
		display: grid;
		gap: 0.75rem;
		justify-items: start;
	}

	.narrow {
		max-width: 420px;
	}

	.status {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 1rem;
	}

	.line {
		font-weight: 600;
	}

	.line.mine {
		padding: 0.2rem 0.6rem;
		background: var(--ink);
		color: var(--paper-raised);
		border-radius: var(--radius);
	}

	.warn {
		color: var(--warn);
		font-weight: 600;
	}

	.banner {
		display: flex;
		flex-wrap: wrap;
		justify-content: space-between;
		align-items: center;
		gap: 0.75rem;
		border: 2px solid var(--ink);
	}

	.result {
		display: grid;
		justify-content: stretch;
	}

	.ratings {
		margin: 0;
		padding-left: 1.1rem;
	}

	.seats {
		list-style: none;
		margin: 0;
		padding: 0;
		display: grid;
		gap: 0.4rem;
		width: 100%;
	}

	.seats li {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 0.6rem;
		padding: 0.5rem 0.75rem;
		border: 1px dashed var(--rule-strong);
		border-radius: var(--radius);
		background: #fff;
	}

	.code {
		font-weight: 800;
		letter-spacing: 0.08em;
		padding: 0.1rem 0.5rem;
	}

	.small-h {
		font-size: var(--step-1);
		margin-bottom: 0.4rem;
	}
</style>
