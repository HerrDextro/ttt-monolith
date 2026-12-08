<script lang="ts">
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { api, ApiFailure, messageOf } from '$lib/api/client';
	import { openStream } from '$lib/api/sse';
	import type { CreateRoomResponse, MyGamesResponse, RoomListItem } from '$lib/api/types';
	import { auth } from '$lib/state.svelte';

	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;

	let rooms = $state<RoomListItem[]>([]);
	let games = $state<MyGamesResponse | null>(null);
	let listError = $state<string | null>(null);

	// Create game
	let variant = $state<'cube4' | 'tesseract'>('cube4');
	let visibility = $state<'public' | 'private'>('public');
	let name = $state(`${auth.user?.username ?? 'My'}'s game`);
	let roomPassword = $state('');
	let createError = $state<string | null>(null);

	// Join by code
	let joinCode = $state('');
	let joinPassword = $state('');
	let needsPassword = $state(false);
	let joinError = $state<string | null>(null);

	onMount(() => {
		api.get<MyGamesResponse>('/api/me/games').then((g) => (games = g)).catch(() => {});
		return openStream('/api/lobby/events', {
			token: auth.token,
			onEvent: (event, data) => {
				if (event === 'rooms') rooms = JSON.parse(data);
			},
			onStatus: (s) => (listError = s === 'reconnecting' ? 'Reconnecting to the lobby…' : null)
		});
	});

	async function create(e: SubmitEvent) {
		e.preventDefault();
		createError = null;
		try {
			const res = await api.post<CreateRoomResponse>('/api/rooms', {
				variant,
				visibility,
				name,
				password: visibility === 'private' ? roomPassword : undefined
			});
			goto(`/room/${res.code}`);
		} catch (err) {
			createError = messageOf(err);
		}
	}

	async function join(code: string, password?: string) {
		joinError = null;
		try {
			await api.post(`/api/rooms/${code.trim().toUpperCase()}/join`, { password: password || undefined });
			goto(`/room/${code.trim().toUpperCase()}`);
		} catch (err) {
			if (err instanceof ApiFailure && err.code === 'room_password_required') {
				joinCode = code;
				needsPassword = true;
				joinError = 'This room is private. Enter its password.';
			} else {
				joinError = messageOf(err);
			}
		}
	}

	function submitJoin(e: SubmitEvent) {
		e.preventDefault();
		join(joinCode, joinPassword);
	}
</script>

<svelte:head><title>Lobby · Cube4</title></svelte:head>

<div class="lobby">
	{#if games?.active}
		<a class="back panel" href={`/room/${games.active.code}`}>
			<strong>Back to your game</strong>
			<span>{games.active.name}, {VARIANT_NAMES[games.active.variant]} with {games.active.players.join(', ')}</span>
		</a>
	{/if}

	<section class="open">
		<div class="title">
			<h1>Open games</h1>
			{#if listError}<span class="muted small">{listError}</span>{/if}
		</div>
		{#if rooms.length}
			<table class="rows">
				<thead>
					<tr><th>Room</th><th>Variant</th><th>Players</th><th><span class="sr-only">Join</span></th></tr>
				</thead>
				<tbody>
					{#each rooms as r (r.code)}
						<tr>
							<td><strong>{r.name}</strong> <span class="muted small">{r.code}</span></td>
							<td>{VARIANT_NAMES[r.variant]}</td>
							<td>{r.seats}/3 <span class="muted small">{r.players.join(', ')}</span></td>
							<td class="act"><button onclick={() => join(r.code)}>Join</button></td>
						</tr>
					{/each}
				</tbody>
			</table>
		{:else}
			<p class="empty muted">No public games are waiting for players. Create one below and share its code.</p>
		{/if}
	</section>

	<div class="cols">
		<form class="panel stack" onsubmit={create}>
			<h2>Create a game</h2>
			<div class="seg" role="group" aria-label="Variant">
				<button type="button" aria-pressed={variant === 'cube4'} onclick={() => (variant = 'cube4')}>Cube4</button>
				<button type="button" aria-pressed={variant === 'tesseract'} onclick={() => (variant = 'tesseract')}>TTTesseract</button>
			</div>
			<div class="seg" role="group" aria-label="Visibility">
				<button type="button" aria-pressed={visibility === 'public'} onclick={() => (visibility = 'public')}>Public</button>
				<button type="button" aria-pressed={visibility === 'private'} onclick={() => (visibility = 'private')}>Private</button>
			</div>
			<label class="field">Room name <input bind:value={name} maxlength="40" required /></label>
			<label class="field">
				Room password
				<input
					bind:value={roomPassword}
					type="password"
					autocomplete="new-password"
					disabled={visibility === 'public'}
					required={visibility === 'private'}
					minlength="4"
					placeholder={visibility === 'public' ? 'Only for private rooms' : ''}
				/>
			</label>
			<p class="muted small">
				{visibility === 'public'
					? 'Anyone in the lobby can join.'
					: 'Hidden from the lobby. Players join with the room code and password.'}
			</p>
			{#if createError}<p class="error" role="alert">{createError}</p>{/if}
			<button class="primary" type="submit">Create game</button>
		</form>

		<div class="stack">
			<form class="panel stack" onsubmit={submitJoin}>
				<h2>Join by code</h2>
				<label class="field">Room code <input bind:value={joinCode} maxlength="6" autocapitalize="characters" required /></label>
				{#if needsPassword}
					<label class="field">Room password <input bind:value={joinPassword} type="password" required /></label>
				{/if}
				{#if joinError}<p class="error" role="alert">{joinError}</p>{/if}
				<button type="submit">Join game</button>
			</form>

			<div class="panel stack">
				<h2>Play on this device</h2>
				<p class="muted small">Three players take turns on one screen, or fill seats with bots. Not rated.</p>
				<div class="links">
					<a class="button" href="/local/cube4">Local Cube4</a>
					<a class="button" href="/local/tesseract">Local TTTesseract</a>
				</div>
				<p class="muted small">The sandbox lets you place any mark anywhere to work out strategies.</p>
				<div class="links">
					<a class="button" href="/sandbox/cube4">Cube4 sandbox</a>
					<a class="button" href="/sandbox/tesseract">TTTesseract sandbox</a>
				</div>
			</div>
		</div>
	</div>

	{#if games?.adjourned.length}
		<section>
			<h2>Adjourned games</h2>
			<p class="muted small">They continue once all players open them again. Unfinished games expire after 7 days.</p>
			<table class="rows">
				<tbody>
					{#each games.adjourned as g (g.code)}
						<tr>
							<td><strong>{g.name}</strong> <span class="muted small">{g.code}</span></td>
							<td>{VARIANT_NAMES[g.variant]}</td>
							<td>{g.players.join(', ')}</td>
							<td class="act"><a class="button" href={`/room/${g.code}`}>Open</a></td>
						</tr>
					{/each}
				</tbody>
			</table>
		</section>
	{/if}
</div>

<style>
	.lobby {
		display: grid;
		gap: 1.75rem;
	}

	.back {
		display: grid;
		gap: 0.15rem;
		color: var(--ink);
		text-decoration: none;
		border: 2px solid var(--ink);
	}

	.title {
		display: flex;
		align-items: baseline;
		gap: 1rem;
		margin-bottom: 0.5rem;
	}

	.open {
		background: var(--paper-raised);
		border: 1px solid var(--rule-strong);
		border-radius: var(--radius);
		padding: 1rem 1.125rem;
	}

	.empty {
		padding: 0.75rem 0;
	}

	.act {
		text-align: right;
	}

	.cols {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(300px, 1fr));
		gap: 1.25rem;
		align-items: start;
	}

	.stack {
		display: grid;
		gap: 0.75rem;
		align-content: start;
	}

	.stack .seg {
		justify-self: start;
	}

	.links {
		display: flex;
		flex-wrap: wrap;
		gap: 0.5rem;
	}

	h2 {
		font-size: var(--step-1);
	}
</style>
