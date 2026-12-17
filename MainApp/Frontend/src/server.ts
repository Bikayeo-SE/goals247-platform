import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { createProxyMiddleware } from 'http-proxy-middleware';
import { join } from 'node:path';
import type { ClientRequest, IncomingMessage } from 'node:http';

const browserDistFolder = join(import.meta.dirname, '../browser');

const app = express();
const angularApp = new AngularNodeAppEngine();

const backendHost = process.env['BACKEND_HOST'] || 'mainapp_backend:8080';
const srsHost = process.env['SRS_HOST'] || '127.0.0.1:1';
function normalizeBackendTarget(value: string): string {
  const raw = (value || '').trim();
  if (!raw) return '';
  if (/^https?:\/\//i.test(raw)) return raw;
  return raw.includes(':') ? `http://${raw}` : `https://${raw}`;
}

const backendTarget = normalizeBackendTarget(backendHost);

const apiProxy = createProxyMiddleware({
  target: backendTarget,
  changeOrigin: true,
  followRedirects: true,
  pathRewrite: (path) => `/api${path}`,
});

const hubsProxy = createProxyMiddleware({
  target: backendTarget,
  changeOrigin: true,
  followRedirects: true,
  pathRewrite: (path) => `/hubs${path}`,
  ws: true,
});

const streamProxy = createProxyMiddleware({
  target: `http://${srsHost}`,
  changeOrigin: true,
});

function getFirstHeaderValue(value: unknown): string {
  if (Array.isArray(value)) return String(value[0] || '');
  return typeof value === 'string' ? value : '';
}

function getPublicOrigin(req: express.Request): string {
  const xfProtoRaw = getFirstHeaderValue(req.headers['x-forwarded-proto']);
  const xfProto = (xfProtoRaw.split(',')[0] || '').trim();
  const proto = xfProto || ((req.socket as any)?.encrypted ? 'https' : 'http');

  const xfHostRaw = getFirstHeaderValue(req.headers['x-forwarded-host']);
  const host = (xfHostRaw.split(',')[0] || '').trim() || getFirstHeaderValue(req.headers.host) || 'goals247.net';
  return `${proto}://${host}`;
}

const sitemapProxy = createProxyMiddleware({
  target: backendTarget,
  changeOrigin: true,
  followRedirects: true,
  pathRewrite: () => '/api/v1/sitemap',
  on: {
    proxyReq(proxyReq: ClientRequest, req: IncomingMessage) {
      const origin = getPublicOrigin(req as unknown as express.Request);
      const url = new URL(origin);
      proxyReq.setHeader('X-Forwarded-Proto', url.protocol.replace(':', ''));
      proxyReq.setHeader('X-Forwarded-Host', url.host);
    },
  },
});

/**
 * Example Express Rest API endpoints can be defined here.
 * Uncomment and define endpoints as necessary.
 *
 * Example:
 * ```ts
 * app.get('/api/{*splat}', (req, res) => {
 *   // Handle API request
 * });
 * ```
 */

app.use('/api', apiProxy);
app.use('/hubs', hubsProxy);
app.use('/stream', streamProxy);

app.get('/robots.txt', (req, res) => {
  const origin = getPublicOrigin(req);
  const lines = [
    'User-agent: *',
    'Allow: /',
    'Disallow: /api/',
    'Disallow: /hubs/',
    'Disallow: /stream/',
    'Disallow: /auth/',
    'Disallow: /account/',
    `Sitemap: ${origin}/sitemap.xml`,
    '',
  ];
  res.setHeader('Content-Type', 'text/plain; charset=utf-8');
  res.setHeader('Cache-Control', 'public, max-age=3600');
  res.status(200).send(lines.join('\n'));
});

app.head('/sitemap.xml', (req, res) => {
  res.setHeader('Content-Type', 'application/xml; charset=utf-8');
  res.setHeader('Cache-Control', 'public, max-age=3600');
  res.status(200).end();
});

app.use('/sitemap.xml', sitemapProxy);

app.use((req, res, next) => {
  const url = req.url || '/';
  const m = url.match(/^\/(en|vi|zh|th)(?=\/|$)/);
  if (m) {
    const prefix = `/${m[1]}`;
    req.headers['x-goals247-lang'] = m[1];
    const internalUrl = url.slice(prefix.length) || '/';
    req.url = internalUrl;
    req.originalUrl = internalUrl;
    return next();
  }

  if (
    !url.startsWith('/api') &&
    !url.startsWith('/hubs') &&
    !url.startsWith('/stream') &&
    !/\.[a-zA-Z0-9]+($|\?)/.test(url)
  ) {
    res.redirect(302, `/en${url === '/' ? '' : url}`);
    return;
  }

  next();
});

/**
 * Serve static files from /browser
 */
app.use(
  express.static(browserDistFolder, {
    maxAge: '1y',
    index: false,
    redirect: false,
  }),
);

/**
 * Handle all other requests by rendering the Angular application.
 */
app.use((req, res, next) => {
  const internalPath = (req.url || '').split('?')[0];
  if (internalPath.startsWith('/auth') || internalPath.startsWith('/account')) {
    res.setHeader('X-Robots-Tag', 'noindex, nofollow');
  }

  angularApp
    .handle(req)
    .then((response) => (response ? writeResponseToNodeResponse(response, res) : next()))
    .catch(next);
});

/**
 * Start the server if this module is the main entry point, or it is ran via PM2.
 * The server listens on the port defined by the `PORT` environment variable, or defaults to 4000.
 */
if (isMainModule(import.meta.url) || process.env['pm_id']) {
  const port = process.env['PORT'] || 4000;
  const server = app.listen(port, (error) => {
    if (error) {
      throw error;
    }

    console.log(`Node Express server listening on http://localhost:${port}`);
  });

  server.on('upgrade', hubsProxy.upgrade);
}

/**
 * Request handler used by the Angular CLI (for dev-server and during build) or Firebase Cloud Functions.
 */
export const reqHandler = createNodeRequestHandler(app);
