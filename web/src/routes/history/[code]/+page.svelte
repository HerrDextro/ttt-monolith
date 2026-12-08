<script lang="ts">
	import { onMount } from 'svelte';
	import { page } from '$app/state';
	import { api, messageOf } from '$lib/api/client';
	import type { RoomSnapshot } from '$lib/api/types';
	import GameBoard from '$lib/components/GameBoard.svelte';
	import MoveList from '$lib/components/MoveList.svelte';
	import PlayerChips from '$lib/components/PlayerChips.svelte';
	import { Game } from '$lib/engine/game';
	import { PLAYER_NAMES } from '$lib/state.svelte';

	const code = $derived(page.params.code!.toUpperCase());
	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;

	let snapshot = $state<RoomSnapshot | null>(null);
	let error = $state<string | null>(null);
	let step = $state(0);

	onMount(async () => {
		try {
			snapshot = await api.get<RoomSnapshot>(`/api/history/${code}`);
			step = snapshot.moves.length;
		} catch (e) {
			error = messageOf(e);
		}
	});

	// The position after `step` moves.
	const game = $derived.by(() => {
		if (!snapshot) return null;
		return Game.replay(
			snapshot.variant,
			snapshot.moves.slice(0, step).map((m) => ({ pane: m.pane, cell: m.cell }))
		);
	});

	function key(e: KeyboardEvent) {
		if (!snapshot || (e.target as HTMLElement)?.tagName === 'INPUT') return;
		if (e.key === 'ArrowLeft') step = Math.max(0, step - 1);
		if (e.key === 'ArrowRight') step = Math.min(snapshot.moves.length, step + 1);
		if (e.key === 'Home') step = 0;
		if (e.key === 'End') step = snapshot.moves.length;
	}

	const RESULT_TEXT: Record<string, string> = {
		win: 'won',
		second: 'placed second',
		loss: 'lost',
		draw: 'drew',
		abandoned: 'left the game',
		no_result: 'no result'
	};
</script>

<svelte:window onkeydown={key} />
<svelte:head><title>Replay {code} · Cube4</title></svelte:head>

{#if error}
	<p class="error" role="alert">{error}</p>
{:else if snapshot && game}
	<div class="page">
		<div class="top">
			<div>
				<h1>{snapshot.name}</h1>
				<p class="muted">
					{VARIANT_NAMES[snapshot.variant]} replay, room {snapshot.code}{snapshot.endedAt
						? `, ended ${new Date(snapshot.endedAt).toLocaleString()}`
						: ''}
				</p>
			</div>
			<a class="button" href="/history">All games</a>
		</div>

		<PlayerChips seats={snapshot.seats.map((s) => ({ name: s.name, status: s.botId ? 'bot' : undefined }))} />
		{#if snapshot.result}
			<p class="results">
				{#each snapshot.result.seats as s (s.seat)}
					<span>{snapshot.seats[s.seat]?.name} ({PLAYER_NAMES[s.seat]}) {RESULT_TEXT[s.result]}</span>
				{/each}
			</p>
		{/if}

		<div class="controls panel">
			<button onclick={() => (step = 0)} disabled={step === 0} aria-label="First move">⏮</button>
			<button onclick={() => (step = Math.max(0, step - 1))} disabled={step === 0}>Previous</button>
			<input
				type="range"
				min="0"
				max={snapshot.moves.length}
				bind:value={step}
				aria-label="Move"
			/>
			<button onclick={() => (step = Math.min(snapshot!.moves.length, step + 1))} disabled={step === snapshot.moves.length}>Next</button>
			<button onclick={() => (step = snapshot!.moves.length)} disabled={step === snapshot.moves.length} aria-label="Last move">⏭</button>
			<span class="count">Move {step} of {snapshot.moves.length}</span>
			<span class="muted small">Arrow keys step through the game.</span>
		</div>

		<GameBoard
			variant={snapshot.variant}
			position={game.position}
			tick={step}
			winningLines={game.result?.lines ?? []}
			lastMove={game.moves.at(-1) ?? null}
		/>

		<section class="panel">
			<h2 class="small-h">Moves</h2>
			<MoveList
				variant={snapshot.variant}
				moves={snapshot.moves.map((m) => ({ pane: m.pane, cell: m.cell }))}
				current={step}
				onSelect={(n) => (step = n)}
			/>
		</section>
	</div>
{:else}
	<p class="muted">Loading replay…</p>
{/if}

<style>
	.page {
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

	.results {
		display: flex;
		flex-wrap: wrap;
		gap: 0.25rem 1.25rem;
		font-weight: 600;
	}

	.controls {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 0.6rem;
	}

	.controls input[type='range'] {
		flex: 1 1 200px;
		accent-color: var(--ink);
		border: 0;
		padding: 0;
		background: transparent;
	}

	.count {
		font-weight: 650;
	}

	.small-h {
		font-size: var(--step-1);
		margin-bottom: 0.4rem;
	}
</style>
