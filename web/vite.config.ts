import { sveltekit } from '@sveltejs/kit/vite';
import { defineConfig } from 'vitest/config';

export default defineConfig({
	plugins: [sveltekit()],
	server: {
		// `dotnet run` in src/Cube4.Api listens on 5080.
		proxy: { '/api': { target: 'http://localhost:5080', changeOrigin: false } }
	},
	test: { include: ['src/**/*.test.ts'] }
});
