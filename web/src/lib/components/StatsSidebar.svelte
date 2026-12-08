<script lang="ts">
	import { api, messageOf } from '$lib/api/client';
	import type { MeResponse, VariantStats } from '$lib/api/types';
	import { statsVersion } from '$lib/state.svelte';

	let tab = $state<'cube4' | 'tesseract'>('cube4');
	let me = $state<MeResponse | null>(null);
	let error = $state<string | null>(null);

	$effect(() => {
		void statsVersion.value;
		api
			.get<MeResponse>('/api/me')
			.then((r) => {
				me = r;
				error = null;
			})
			.catch((e) => (error = messageOf(e)));
	});

	const stats = $derived<VariantStats | null>(me ? me[tab] : null);
</script>

<aside class="panel" aria-label="Your stats">
	<div class="head">
		<h2>Your stats</h2>
		<div class="seg" role="group" aria-label="Variant">
			<button aria-pressed={tab === 'cube4'} onclick={() => (tab = 'cube4')}>Cube4</button>
			<button aria-pressed={tab === 'tesseract'} onclick={() => (tab = 'tesseract')}>TTTesseract</button>
		</div>
	</div>

	{#if error}
		<p class="error small">{error}</p>
	{:else if stats}
		<div class="rank">
			<span class="big">{stats.rank ? `#${stats.rank}` : '–'}</span>
			<span class="muted small">
				{stats.rank ? 'global rank' : 'Play a rated game to get a rank'}
			</span>
		</div>
		<dl>
			<div><dt>Rating</dt><dd>{stats.rating.toFixed(1)}</dd></div>
			<div><dt>Win rate</dt><dd>{stats.winRate.toFixed(1)} %</dd></div>
			<div><dt>Won</dt><dd>{stats.wins}</dd></div>
			<div><dt>Second</dt><dd>{stats.seconds}</dd></div>
			<div><dt>Lost</dt><dd>{stats.losses}</dd></div>
			<div><dt>Drawn</dt><dd>{stats.draws}</dd></div>
		</dl>
		<p class="muted small">{stats.games} rated {stats.games === 1 ? 'game' : 'games'}. Bot and local games don’t count.</p>
	{:else}
		<p class="muted small">Loading…</p>
	{/if}
</aside>

<style>
	aside {
		display: grid;
		gap: 0.9rem;
		align-content: start;
	}

	.head {
		display: grid;
		gap: 0.6rem;
	}

	.head h2 {
		font-size: var(--step-1);
	}

	.seg button {
		font-size: var(--step--1);
	}

	.rank {
		display: grid;
	}

	.big {
		font-size: 2.6rem;
		font-weight: 800;
		font-stretch: 75%;
		line-height: 1;
		letter-spacing: -0.02em;
	}

	dl {
		margin: 0;
		display: grid;
		grid-template-columns: 1fr 1fr;
		gap: 0.5rem 1rem;
	}

	dl div {
		border-top: 1px solid var(--rule-strong);
		padding-top: 0.25rem;
	}

	dt {
		font-size: var(--step--1);
		color: var(--ink-soft);
	}

	dd {
		margin: 0;
		font-size: var(--step-1);
		font-weight: 650;
	}
</style>
