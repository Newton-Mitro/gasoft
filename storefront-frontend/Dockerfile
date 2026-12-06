FROM node:22-bookworm-slim AS build
WORKDIR /app
ARG STOREFRONT_STORE_SLUG=apple
ENV STOREFRONT_STORE_SLUG=${STOREFRONT_STORE_SLUG}
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginx:1.27-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/finora-storefront/browser/ /usr/share/nginx/html/
EXPOSE 80
