FROM node:22-alpine AS build
WORKDIR /app
COPY StreamerPortal/Frontend/package*.json ./
RUN npm install
COPY StreamerPortal/Frontend/. .
RUN npm run build

FROM nginx:alpine
COPY --from=build /app/dist/Frontend/browser /usr/share/nginx/html
COPY StreamerPortal/Frontend/nginx.conf /etc/nginx/conf.d/default.conf
COPY StreamerPortal/Frontend/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh
EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
