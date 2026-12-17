FROM node:22-alpine AS build
WORKDIR /app
COPY MainApp/Frontend/package*.json ./
RUN npm ci
COPY MainApp/Frontend/. .
RUN npm run build

FROM node:22-alpine
WORKDIR /app
ENV NODE_ENV=production
COPY --from=build /app/dist/Frontend /app/dist/Frontend
COPY MainApp/Frontend/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh
EXPOSE 4000
ENTRYPOINT ["/docker-entrypoint.sh"]
