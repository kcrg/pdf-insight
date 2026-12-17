import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

export default defineConfig(({ command, isPreview }) => ({
  base: command === "build" || isPreview ? "/pdf-insight/" : "/",
  plugins: [react()],
  server: {
    proxy: {
      "/api": "http://localhost:5080",
    },
  },
}));
