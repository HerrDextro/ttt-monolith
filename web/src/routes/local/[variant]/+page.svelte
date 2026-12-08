<script lang="ts">
	import { onMount, untrack } from 'svelte';
	import { page } from '$app/state';
	import { api, messageOf } from '$lib/api/client';
	import type { AiModel, AiMoveResponse } from '$lib/api/types';
	import GameBoard from '$lib/components/GameBoard.svelte';
	import MoveList from '$lib/components/MoveList.svelte';
	import PlayerChips from '$lib/components/PlayerChips.svelte';
	import type { Variant } from '$lib/engine/geometry';
	import { Game, type Move } from '$lib/engine/game';
	import { formatMove } from '$lib/engine/notation';
	import { PLAYER_NAMES } from '$lib/state.svelte';

	const variant = $derived<Variant>(page.params.variant === 'tesseract' ? 'tesseract' : 'cube4');
	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;

	/** 'human' or a bot id, per seat. */
	let seats = $state<string[]>(['human', 'human', 'human']);
	let bots = $state<AiModel[]>([]);
	let game = $state<Game>(new Game('cube4'));
	let tick = $state(0);
	let thinking = $state(false);
	let error = $state<string | null>(null);
	let generation = 0;

	onMount(() => {
		api.get<AiModel[]>('/api/ai/models').then((m) => (bots = m)).catch(() => {});
	});

	$effect(() => {
		// New game whenever the variant changes.
		void variant;
		untrack(restart);
	});

	function restart() {
		generation++;
		game = new Game(variant);
		thinking = false;
		error = null;
		tick++;
		botTurn();
	}

	const seatIsHuman = (i: number) => seats[i] === 'human';

	function play(m: Move) {
		if (game.over || !seatIsHuman(game.turn) || thinking) return;
		game.apply(m);
		tick++;
		botTurn();
	}

	async function botTurn() {
		if (game.over || seatIsHuman(game.turn)) return;
		const gen = generation;
		thinking = true;
		error = null;
		try {
			await new Promise((r) => setTimeout(r, 350));
			const res = await api.post<AiMoveResponse>(`/api/ai/${seats[game.turn]}/move`, {
				variant,
				moves: game.moves.map((m) => formatMove(variant, m))
			});
			if (gen !== generation) return;
			game.apply({ pane: res.pane, cell: res.cell });
			tick++;
		} catch (e) {
			error = `The bot couldn’t move: ${messageOf(e)}`;
			return;
		} finally {
			if (gen === generation) thinking = false;
		}
		botTurn();
	}

	function undo() {
		generation++;
		thinking = false;
		// Take back moves until it is a human's turn again.
		do game.undo();
		while (game.moves.length > 0 && !seatIsHuman(game.turn));
		tick++;
	}

	function setSeat(i: number, value: string) {
		seats[i] = value;
		restart();
	}

	const status = $derived.by(() => {
		void tick;
		const r = game.result;
		if (r?.draw) return 'The board is full. Draw.';
		if (r) {
			const order = [0, 1, 2].filter((s) => r.placements[s] <= r.holders.length).sort((a, b) => r.placements[a] - r.placements[b]);
			return `${PLAYER_NAMES[order[0]]} wins${r.clean ? '.' : ` (shared finish: ${order.map((s) => PLAYER_NAMES[s]).join(', ')}).`}`;
		}
		return thinking ? `${PLAYER_NAMES[game.turn]} (bot) is thinking…` : `${PLAYER_NAMES[game.turn]} to move.`;
	});
</script>

<svelte:head><title>Local {VARIANT_NAMES[variant]} · Cube4</title></svelte:head>

<div class="page">
	<div class="top">
		<div>
			<h1>Local {VARIANT_NAMES[variant]}</h1>
			<p class="muted">Three players on this device. Not rated.</p>
		</div>
		<div class="actions">
			<a class="button" href={variant === 'cube4' ? '/local/tesseract' : '/local/cube4'}>
				Switch to {variant === 'cube4' ? 'TTTesseract' : 'Cube4'}
			</a>
			<button onclick={undo} disabled={game.moves.length === 0}>Undo</button>
			<button class="primary" onclick={restart}>New game</button>
		</div>
	</div>

	<div class="seats panel">
		{#each [0, 1, 2] as i (i)}
			<label class="field">
				Seat {PLAYER_NAMES[i]}
				<select value={seats[i]} onchange={(e) => setSeat(i, e.currentTarget.value)}>
					<option value="human">Player</option>
					{#each bots.filter((b) => b.variants.includes(variant)) as b (b.id)}
						<option value={b.id}>{b.name}</option>
					{/each}
				</select>
			</label>
		{/each}
		<p class="muted small">Bots run on the server, so games with bots need a connection.</p>
	</div>

	<div class="status">
		<PlayerChips
			seats={seats.map((s, i) => ({ name: s === 'human' ? `Player ${PLAYER_NAMES[i]}` : 'Bot', status: s === 'human' ? 'local' : 'bot' }))}
			turn={game.over ? null : game.turn}
		/>
		<p class="line">{status}</p>
		{#if error}<p class="error" role="alert">{error}</p>{/if}
	</div>

	<GameBoard
		{variant}
		position={game.position}
		{tick}
		canPlay={!game.over && seatIsHuman(game.turn) && !thinking}
		nextPlayer={game.turn}
		winningLines={game.result?.lines ?? []}
		lastMove={game.moves.at(-1) ?? null}
		onPlay={play}
	/>

	<section class="panel">
		<h2 class="small-h">Moves</h2>
		{#key tick}<MoveList {variant} moves={[...game.moves]} />{/key}
	</section>
</div>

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

	.actions {
		display: flex;
		flex-wrap: wrap;
		gap: 0.5rem;
	}

	.seats {
		display: flex;
		flex-wrap: wrap;
		align-items: end;
		gap: 1rem;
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

	.small-h {
		font-size: var(--step-1);
		margin-bottom: 0.4rem;
	}
</style>
