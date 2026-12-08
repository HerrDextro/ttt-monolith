<script lang="ts">
	import { untrack } from 'svelte';
	import { page } from '$app/state';
	import GameBoard from '$lib/components/GameBoard.svelte';
	import Mark from '$lib/components/Mark.svelte';
	import { ALL_PANES, CELLS, isPlayable, type Pane, type Variant } from '$lib/engine/geometry';
	import { Position, type Move } from '$lib/engine/game';
	import { formatMove, parseMove } from '$lib/engine/notation';
	import { PLAYER_NAMES, settings } from '$lib/state.svelte';

	const variant = $derived<Variant>(page.params.variant === 'tesseract' ? 'tesseract' : 'cube4');
	const VARIANT_NAMES = { cube4: 'Cube4', tesseract: 'TTTesseract' } as const;

	let position = $state(new Position('cube4'));
	let tick = $state(0);
	/** 0..2 = place that player's mark, -1 = eraser. */
	let tool = $state(0);
	let text = $state('');
	let textError = $state<string | null>(null);

	$effect(() => {
		const v = variant;
		untrack(() => {
			position = new Position(v);
			tick++;
		});
	});

	function pick(m: Move) {
		const current = position.markAt(m.pane, m.cell);
		position.set(m.pane, m.cell, tool === -1 || current === tool ? -1 : tool);
		tick++;
	}

	function clear() {
		position = new Position(variant);
		tick++;
	}

	const analysis = $derived.by(() => {
		void tick;
		const lines = [0, 1, 2].map((p) => position.completedLines(p));
		const threats = new Map<string, number[]>();
		for (const p of [0, 1, 2])
			for (const sq of position.threatSquares(p)) {
				const key = `${sq.pane}:${sq.cell}`;
				threats.set(key, [...(threats.get(key) ?? []), p]);
			}
		const marks: number[] = [0, 0, 0];
		for (const pane of ALL_PANES)
			for (let c = 0; c < CELLS; c++) {
				const m = position.markAt(pane, c);
				if (m >= 0) marks[m]++;
			}
		return { lines, threats, marks, threatCounts: [0, 1, 2].map((p) => [...threats.values()].filter((v) => v.includes(p)).length) };
	});

	/** The position as text: one "player pane:xyz" per mark, so it can be saved and loaded. */
	function exportText() {
		const rows: string[] = [];
		for (const pane of ALL_PANES)
			for (let c = 0; c < CELLS; c++) {
				const m = position.markAt(pane, c);
				if (m >= 0) rows.push(`${PLAYER_NAMES[m]} ${formatMove(variant, { pane, cell: c })}`);
			}
		text = rows.join('\n');
		textError = null;
	}

	function importText() {
		const next = new Position(variant);
		for (const raw of text.split('\n').map((l) => l.trim()).filter(Boolean)) {
			const [who, sq] = raw.split(/\s+/);
			const player = PLAYER_NAMES.indexOf(who as (typeof PLAYER_NAMES)[number]);
			const move = sq ? parseMove(variant, sq) : null;
			if (player < 0 || !move || !isPlayable(variant, move.pane as Pane, move.cell)) {
				textError = `Can’t read “${raw}”. Write one mark per line, like “X 310” or “O T1:120”.`;
				return;
			}
			next.set(move.pane, move.cell, player);
		}
		position = next;
		textError = null;
		tick++;
	}
</script>

<svelte:head><title>{VARIANT_NAMES[variant]} sandbox · Cube4</title></svelte:head>

<div class="page">
	<div class="top">
		<div>
			<h1>{VARIANT_NAMES[variant]} sandbox</h1>
			<p class="muted">No turns: put any mark on any square. Completed lines and winning squares update as you go.</p>
		</div>
		<div class="actions">
			<a class="button" href={variant === 'cube4' ? '/sandbox/tesseract' : '/sandbox/cube4'}>
				Switch to {variant === 'cube4' ? 'TTTesseract' : 'Cube4'}
			</a>
			<button onclick={clear}>Clear board</button>
		</div>
	</div>

	<div class="tools panel">
		<div class="seg" role="group" aria-label="Mark to place">
			{#each [0, 1, 2] as p (p)}
				<button aria-pressed={tool === p} onclick={() => (tool = p)} aria-label={`Place ${PLAYER_NAMES[p]}`}><Mark player={p} size={18} /></button>
			{/each}
			<button aria-pressed={tool === -1} onclick={() => (tool = -1)}>Eraser</button>
		</div>
		<ul class="summary">
			{#each [0, 1, 2] as p (p)}
				<li>
					<Mark player={p} size={16} />
					{analysis.marks[p]} marks,
					{analysis.lines[p].length} {analysis.lines[p].length === 1 ? 'line' : 'lines'},
					{analysis.threatCounts[p]} winning {analysis.threatCounts[p] === 1 ? 'square' : 'squares'}
				</li>
			{/each}
		</ul>
		<p class="muted small">Small coloured tabs in a square's corner mark a square that would complete a line for that player.</p>
	</div>

	<GameBoard
		{variant}
		{position}
		{tick}
		editable
		nextPlayer={tool}
		winningLines={analysis.lines.flat()}
		threats={analysis.threats}
		onPlay={pick}
	/>

	<section class="panel io">
		<h2 class="small-h">Save or load a position</h2>
		<p class="muted small">
			One mark per line, in {variant === 'cube4' ? 'Metric notation (xyz)' : 'pane:xyz notation'}, for example “X {variant === 'cube4'
				? '310'
				: 'T1:120'}”.{variant === 'cube4' && settings.notation === 'imperial' ? ' Saved positions always use Metric.' : ''}
		</p>
		<textarea bind:value={text} rows="6" aria-label="Position as text"></textarea>
		{#if textError}<p class="error" role="alert">{textError}</p>{/if}
		<div class="actions">
			<button onclick={exportText}>Write the board to text</button>
			<button onclick={importText}>Load the text onto the board</button>
		</div>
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

	.tools {
		display: grid;
		gap: 0.6rem;
	}

	.tools .seg {
		justify-self: start;
	}

	.summary {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-wrap: wrap;
		gap: 0.4rem 1.25rem;
	}

	.summary li {
		display: flex;
		align-items: center;
		gap: 0.35rem;
	}

	.io {
		display: grid;
		gap: 0.6rem;
	}

	textarea {
		font: inherit;
		width: 100%;
		border: 1.5px solid var(--rule-strong);
		border-radius: var(--radius);
		padding: 0.5rem;
		background: #fff;
	}

	.small-h {
		font-size: var(--step-1);
	}
</style>
