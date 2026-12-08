<script lang="ts">
	import { COPIES_OF, DIAGONAL_LAYOUTS, layerLayout, type Variant } from '$lib/engine/geometry';
	import type { Move, Position } from '$lib/engine/game';
	import { formatCell } from '$lib/engine/notation';
	import { PLAYER_NAMES, settings } from '$lib/state.svelte';
	import Board3D from './Board3D.svelte';
	import Mark from './Mark.svelte';
	import PaneGrid from './PaneGrid.svelte';

	let {
		variant,
		position,
		tick,
		canPlay = false,
		editable = false,
		nextPlayer = null,
		winningLines = [],
		threats = new Map<string, number[]>(),
		lastMove = null,
		onPlay
	}: {
		variant: Variant;
		position: Position;
		tick: number;
		canPlay?: boolean;
		editable?: boolean;
		nextPlayer?: number | null;
		winningLines?: number[][];
		threats?: Map<string, number[]>;
		lastMove?: Move | null;
		onPlay?: (m: Move) => void;
	} = $props();

	let hoverCell = $state<number | null>(null);
	let focus3d = $state<number | null>(null);
	const focusCell = $derived(hoverCell ?? focus3d);
	const winning = $derived(new Set(winningLines.flat()));

	const layers = [0, 1, 2, 3].map(layerLayout);
	const diagonalGroups = [
		{ title: 'Seen from the top', layouts: DIAGONAL_LAYOUTS.slice(0, 2) },
		{ title: 'Seen from the front', layouts: DIAGONAL_LAYOUTS.slice(2, 4) },
		{ title: 'Seen from the side', layouts: DIAGONAL_LAYOUTS.slice(4, 6) }
	];

	const info = $derived.by(() => {
		void tick;
		if (focusCell === null) return null;
		const panes = variant === 'cube4' ? COPIES_OF[focusCell].slice(0, 1) : COPIES_OF[focusCell];
		const copies = panes.map((pane) => ({ pane, mark: position.markAt(pane, focusCell) }));
		const owner = position.owner(focusCell);
		const counts = position.copyCounts(focusCell);
		return { cell: focusCell, copies, owner, counts, forWhom: position.countsFor(focusCell) };
	});

	const paneName = (p: string) => (p === 'L' ? 'Layer' : p);
</script>

<div class="board">
	<div class="left">
		<Board3D {variant} {position} {tick} {focusCell} {winningLines} onFocus={(c) => (focus3d = c)} />
		<div class="info panel" aria-live="polite">
			{#if info}
				<h3>Cell {formatCell(variant, info.cell, settings.notation)}</h3>
				{#if variant === 'tesseract'}
					<ul class="copies">
						{#each info.copies as c (c.pane)}
							<li>
								<span>{paneName(c.pane)}</span>
								{#if c.mark >= 0}<Mark player={c.mark} size={16} />{:else}<span class="muted small">empty</span>{/if}
							</li>
						{/each}
					</ul>
				{/if}
				<p class="muted">
					{#if info.owner === -1}
						Nobody holds this cell yet.
					{:else if info.owner >= 0}
						{PLAYER_NAMES[info.owner]} holds this cell{variant === 'tesseract'
							? ` (${info.counts[info.owner]} of ${info.copies.length} copies)`
							: ''}.
					{:else}
						Tied, so it counts for all three players.
					{/if}
				</p>
			{:else}
				<p class="muted">
					Point at a square or click a cell in the cube to see {variant === 'tesseract'
						? 'every copy of that cell and who holds it'
						: 'its coordinates'}.
				</p>
			{/if}
		</div>
	</div>

	<div class="right">
		<section aria-label="Layers">
			<div class="row">
				{#each layers as layout (layout.label)}
					<PaneGrid
						{layout}
						{variant}
						{position}
						{tick}
						{canPlay}
						{editable}
						{nextPlayer}
						{focusCell}
						{winning}
						{threats}
						{lastMove}
						onPick={onPlay}
						onHover={(c) => (hoverCell = c)}
					/>
				{/each}
			</div>
		</section>
		{#if variant === 'tesseract'}
			<div class="diags">
			{#each diagonalGroups as g (g.title)}
				<section class="diag">
					<h3 class="small">{g.title}</h3>
					<div class="row">
						{#each g.layouts as layout (layout.pane)}
							<PaneGrid
								{layout}
								{variant}
								{position}
								{tick}
								{canPlay}
								{editable}
								{nextPlayer}
								{focusCell}
								{winning}
								{threats}
								{lastMove}
								onPick={onPlay}
								onHover={(c) => (hoverCell = c)}
							/>
						{/each}
					</div>
				</section>
			{/each}
			</div>
		{/if}
	</div>
</div>

<style>
	.board {
		display: grid;
		grid-template-columns: minmax(300px, 1fr) minmax(0, 1.15fr);
		gap: 1.25rem;
		align-items: start;
	}

	.left {
		position: sticky;
		top: 0.75rem;
		display: grid;
		gap: 0.75rem;
	}

	.right {
		display: grid;
		gap: 1rem;
	}

	.row {
		display: flex;
		flex-wrap: wrap;
		gap: 0.9rem;
	}

	.diags {
		display: flex;
		flex-wrap: wrap;
		gap: 1rem 2rem;
	}

	.diag {
		display: grid;
		gap: 0.4rem;
	}

	.diag h3 {
		font-size: var(--step--1);
		color: var(--ink-soft);
	}

	.info {
		min-height: 6.5rem;
		display: grid;
		gap: 0.4rem;
		align-content: start;
	}

	.copies {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-wrap: wrap;
		gap: 0.4rem;
	}

	.copies li {
		display: flex;
		align-items: center;
		gap: 0.3rem;
		border: 1px solid var(--rule-strong);
		border-radius: var(--radius);
		padding: 0.1rem 0.45rem;
		font-size: var(--step--1);
		background: #fff;
	}

	@media (max-width: 1100px) {
		.board {
			grid-template-columns: 1fr;
		}

		.left {
			position: static;
		}
	}
</style>
