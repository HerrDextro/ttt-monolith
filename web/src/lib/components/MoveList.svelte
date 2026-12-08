<script lang="ts">
	import type { Variant } from '$lib/engine/geometry';
	import type { Move } from '$lib/engine/game';
	import { formatMove } from '$lib/engine/notation';
	import { settings } from '$lib/state.svelte';
	import Mark from './Mark.svelte';

	let {
		variant,
		moves,
		current = moves.length,
		onSelect
	}: { variant: Variant; moves: Move[]; current?: number; onSelect?: (n: number) => void } = $props();

	const rounds = $derived.by(() => {
		const out: { round: number; cells: { n: number; text: string }[] }[] = [];
		moves.forEach((m, i) => {
			if (i % 3 === 0) out.push({ round: i / 3 + 1, cells: [] });
			out[out.length - 1].cells.push({ n: i + 1, text: formatMove(variant, m, settings.notation) });
		});
		return out;
	});

	let scroller: HTMLDivElement;
	$effect(() => {
		void moves.length;
		if (scroller && current === moves.length) scroller.scrollTop = scroller.scrollHeight;
	});
</script>

<div class="moves" bind:this={scroller}>
	<table class="rows small">
		<thead>
			<tr>
				<th scope="col"><span class="sr-only">Round</span></th>
				{#each [0, 1, 2] as p (p)}<th scope="col"><Mark player={p} size={14} /></th>{/each}
			</tr>
		</thead>
		<tbody>
			{#each rounds as r (r.round)}
				<tr>
					<td class="muted">{r.round}</td>
					{#each r.cells as c (c.n)}
						<td>
							{#if onSelect}
								<button class="quiet move" class:here={c.n === current} onclick={() => onSelect(c.n)}>{c.text}</button>
							{:else}
								<span class:here={c.n === current}>{c.text}</span>
							{/if}
						</td>
					{/each}
				</tr>
			{:else}
				<tr><td colspan="4" class="muted">No moves yet.</td></tr>
			{/each}
		</tbody>
	</table>
</div>

<style>
	.moves {
		max-height: 260px;
		overflow: auto;
	}

	.moves table {
		max-width: 560px;
	}

	td,
	th {
		padding: 0.2rem 0.4rem !important;
	}

	.move {
		padding: 0.05rem 0.3rem;
		font-weight: 500;
		font-size: inherit;
		color: var(--ink);
	}

	.here {
		font-weight: 750;
		text-decoration: underline;
		text-decoration-thickness: 2px;
	}
</style>
