// Create Node.js built-in stubs in node_modules for browser bundle
// Required by p2p-media-loader -> bittorrent-tracker CommonJS code
const fs = require('fs');
const path = require('path');

const nodeModules = path.resolve(__dirname, '..', 'node_modules');

// Modules that need actual polyfills (querystring -> querystring-es3)
const polyfillMap = {
  querystring: 'querystring-es3',
};

// Modules that need empty stubs (never used in browser, but esbuild needs them)
const emptyStubs = [
  'dgram', 'http', 'https', 'net', 'os', 'stream', 'url', 'tls', 'fs', 'path', 'crypto', 'zlib',
];

// 1. Create polyfill wrappers
for (const [name, pkg] of Object.entries(polyfillMap)) {
  const dir = path.join(nodeModules, name);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'package.json'), JSON.stringify({ name, type: 'module', main: 'index.js' }));
  fs.writeFileSync(path.join(dir, 'index.js'),
    `// ESM polyfill for Node.js "${name}" → "${pkg}" in browser\n` +
    `export { stringify, parse, escape, unescape, encode, decode } from '${pkg}';\n` +
    `export { stringify as default } from '${pkg}';\n`);
}

// 2. Create empty stubs
for (const name of emptyStubs) {
  const dir = path.join(nodeModules, name);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'package.json'), JSON.stringify({ name, main: 'index.js' }));
  fs.writeFileSync(path.join(dir, 'index.js'), 'module.exports = {};\n');
}

console.log('[copy-stubs] Created ' + Object.keys(polyfillMap).length + ' polyfills + ' + emptyStubs.length + ' stubs');
