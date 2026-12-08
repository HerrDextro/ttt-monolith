<script lang="ts">
	import { api, messageOf } from '$lib/api/client';
	import type { HistoryItem } from '$lib/api/types';
	import Mark from '$lib/components/Mark.svelte';

	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;
	const RESULT_TEXT: Record<string, string> = {
		win: 'won',
		second: 'second',
		loss: 'lost',
		draw: 'draw',
		abandoned: 'left',
		no_result: 'no result'
	};

	let scope = $state<'mine' | 'all' | 'player'>('mine');
	let variant = $state<'' | 'cube4' | 'tesseract'>('');
	let player = $state('');
	let items = $state<HistoryItem[] | null>(null);
	let error = $state<string | null>(null);
	let skip = $state(0);
	const take = 30;

	async function load(reset = true) {
		if (reset) skip = 0;
		error = null;
		const params = new URLSearchParams({ skip: String(skip), take: String(take) });
		if (variant) params.set('variant', variant);
		if (scope === 'all') params.set('user', '*');
		if (scope === 'player' && player.trim()) params.set('user', player.trim());
		try {
			const page = await api.get<HistoryItem[]>(`/api/history?${params}`);
			items = reset || !items ? page : [...items, ...page];
		} catch (e) {
			error = messageOf(e);
		}
	}

	$effect(() => {
		void scope;
		void variant;
		if (scope !== 'player') load();
	});

	function more() {
		skip += take;
		load(false);
	}

	const when = (iso?: string) => (iso ? new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) : '');
</script>

<svelte:head><title>History · Cube4</title></svelte:head>

<div class="page">
	<h1>Game history</h1>

	<div class="filters panel">
		<div class="seg" role="group" aria-label="Whose games">
			<button aria-pressed={scope === 'mine'} onclick={() => (scope = 'mine')}>My games</button>
			<button aria-pressed={scope === 'all'} onclick={() => (scope = 'all')}>Everyone</button>
			<button aria-pressed={scope === 'player'} onclick={() => (scope = 'player')}>A player</button>
		</div>
		{#if scope === 'player'}
			<form
				class="player"
				onsubmit={(e) => {
					e.preventDefault();
					load();
				}}
			>
				<input bind:value={player} placeholder="Username" aria-label="Username" />
				<button type="submit">Show games</button>
			</form>
		{/if}
		<label class="field inline">
			Variant
			<select bind:value={variant}>
				<option value="">Both</option>
				<option value="cube4">Cube4</option>
				<option value="tesseract">TTTesseract</option>
			</select>
		</label>
	</div>

	{#if error}
		<p class="error" role="alert">{error}</p>
	{:else if items && items.length === 0}
		<p class="muted">No finished games yet. They show up here once a game ends.</p>
	{:else if items}
		<table class="rows">
			<thead>
				<tr><th>Game</th><th>Players</th><th>Moves</th><th>Ended</th><th><span class="sr-only">Replay</span></th></tr>
			</thead>
			<tbody>
				{#each items as g (g.code)}
					<tr>
						<td>
							<strong>{g.name}</strong>
							<div class="muted small">{VARIANT_NAMES[g.variant]}, {g.code}{g.state === 'abandoned' ? ', abandoned' : ''}</div>
						</td>
						<td>
							<ul class="players">
								{#each g.seats as s (s.seat)}
									<li class:won={s.result === 'win'}>
										<Mark player={s.seat} size={14} />
										{s.name}
										{#if s.result}<span class="muted small">{RESULT_TEXT[s.result]}</span>{/if}
									</li>
								{/each}
							</ul>
						</td>
						<td>{g.moves}</td>
						<td class="small">{when(g.endedAt)}</td>
						<td class="act"><a class="button" href={`/history/${g.code}`}>Replay</a></td>
					</tr>
				{/each}
			</tbody>
		</table>
		{#if items.length >= skip + take}
			<button onclick={more}>Show more</button>
		{/if}
	{:else}
		<p class="muted">Loading…</p>
	{/if}
</div>

<style>
	.page {
		display: grid;
		gap: 1rem;
		justify-items: start;
	}

	.page > table {
		justify-self: stretch;
	}

	.filters {
		display: flex;
		flex-wrap: wrap;
		align-items: end;
		gap: 1rem;
		justify-self: stretch;
	}

	.player {
		display: flex;
		gap: 0.5rem;
	}

	.players {
		list-style: none;
		margin: 0;
		padding: 0;
		display: grid;
		gap: 0.1rem;
	}

	.players li {
		display: flex;
		align-items: center;
		gap: 0.35rem;
	}

	.players li.won {
		font-weight: 700;
	}

	.act {
		text-align: right;
	}
</style>
