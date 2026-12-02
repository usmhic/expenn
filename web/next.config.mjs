import { createMDX } from 'fumadocs-mdx/next';
import { existsSync } from 'node:fs';

const rootEnv = new URL('../.env', import.meta.url);
if (existsSync(rootEnv)) process.loadEnvFile(rootEnv);

const withMDX = createMDX();

// .env keeps one name per value; expose the public URLs to client code under the
// names Next.js inlines into the browser bundle.
const publicEnv = Object.fromEntries(
  [
    ['NEXT_PUBLIC_APP_URL', process.env.APP_URL],
    ['NEXT_PUBLIC_API_URL', process.env.API_URL],
  ].filter(([, value]) => value),
);

/** @type {import('next').NextConfig} */
const config = {
  reactStrictMode: true,
  output: 'standalone',
  env: publicEnv,
  async rewrites() {
    return [
      {
        source: '/docs/:path*.mdx',
        destination: '/llms.mdx/docs/:path*',
      },
    ];
  },
};

export default withMDX(config);
