<script lang="ts" module>
	export interface ChipSeat {
		name: string;
		status?: 'online' | 'disconnected' | 'offline' | 'bot' | 'local';
		graceEndsAt?: string;
		you?: boolean;
	}
</script>

<script lang="ts">
	import { onMount } from 'svelte';
	import Mark from './Mark.svelte';

	let { seats, turn = null }: { seats: ChipSeat[]; turn?: number | null } = $props();

	let now = $state(Date.now());
	onMount(() => {
		const t = setInterval(() => (now = Date.now()), 1000);
		return () => clearInterval(t);
	});

	function statusText(s: ChipSeat) {
		if (s.status === 'bot') return 'bot';
		if (s.status === 'disconnected' && s.graceEndsAt) {
			const left = Math.max(0, Math.ceil((Date.parse(s.graceEndsAt) - now) / 1000));
			return `reconnecting, ${left} s`;
		}
		if (s.status === 'offline') return 'away';
		return '';
	}
</script>

<ol class="chips" aria-label="Players">
	{#each seats as s, i (i)}
		<li class:turn={turn === i} class:away={s.status === 'disconnected' || s.status === 'offline'} style:--pc={['var(--x)', 'var(--o)', 'var(--d)'][i]}>
			<Mark player={i} size={18} />
			<span class="name">{s.name}{s.you ? ' (you)' : ''}</span>
			{#if statusText(s)}<span class="status small">{statusText(s)}</span>{/if}
			{#if turn === i}<span class="sr-only">to move</span>{/if}
		</li>
	{/each}
</ol>

<style>
	.chips {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-wrap: wrap;
		gap: 0.5rem;
	}

	li {
		display: flex;
		align-items: center;
		gap: 0.4rem;
		padding: 0.3rem 0.7rem 0.3rem 0.5rem;
		border: 1.5px solid var(--rule-strong);
		border-radius: 999px;
		background: var(--paper-raised);
		font-weight: 600;
	}

	li.turn {
		border-color: var(--pc);
		box-shadow: 0 0 0 2px color-mix(in srgb, var(--pc) 25%, transparent);
	}

	li.away .name {
		color: var(--ink-faint);
	}

	.status {
		color: var(--warn);
		font-weight: 500;
	}
</style>
