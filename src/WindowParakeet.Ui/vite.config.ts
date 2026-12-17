import tailwindcss from "@tailwindcss/vite"
import react from "@vitejs/plugin-react"
import { defineConfig } from "vite"

export default defineConfig({
  base: "./",
  plugins: [react(), tailwindcss()],
  resolve: { alias: { "@": "/src" } },
  // WebView2 is kept up to date by Windows, so no code for old browsers is needed.
  build: { target: "esnext", license: { fileName: "licenses.md" }, chunkSizeWarningLimit: 900 },
})
