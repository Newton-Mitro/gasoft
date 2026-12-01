import { readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

const rootEnvPath = fileURLToPath(new URL('../../.env', import.meta.url));
const outputPath = fileURLToPath(
  new URL('../public/storefront-config.json', import.meta.url),
);
const defaultStoreSlug = 'apple';

let rootEnv = '';
try {
  rootEnv = await readFile(rootEnvPath, 'utf8');
} catch (error) {
  if (error?.code !== 'ENOENT') throw error;
}

const storeSlug =
  process.env.STOREFRONT_STORE_SLUG?.trim() ||
  readStoreSlug(rootEnv) ||
  defaultStoreSlug;

if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(storeSlug)) {
  throw new Error('STOREFRONT_STORE_SLUG must be a lowercase URL slug.');
}

await writeFile(outputPath, `${JSON.stringify({ storeSlug })}\n`);

function readStoreSlug(envContents) {
  const line = envContents
    .split(/\r?\n/)
    .find(candidate => /^\s*(?:export\s+)?STOREFRONT_STORE_SLUG\s*=/.test(candidate));
  if (!line) return '';

  let value = line.replace(/^\s*(?:export\s+)?STOREFRONT_STORE_SLUG\s*=\s*/, '').trim();
  if (
    (value.startsWith('"') && value.endsWith('"')) ||
    (value.startsWith("'") && value.endsWith("'"))
  ) {
    value = value.slice(1, -1);
  } else {
    value = value.replace(/\s+#.*$/, '').trim();
  }

  return value;
}
