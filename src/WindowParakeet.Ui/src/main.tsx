import { MotionConfig } from "motion/react"
import { Tooltip } from "radix-ui"
import { StrictMode } from "react"
import { createRoot } from "react-dom/client"
import { App } from "./app"
import { Dialogs } from "./components/ui/dialogs"
import { MeetingPanel } from "./meeting"
import "./styles.css"

// Without this, a file dropped in the wrong place would replace the whole page.
for (const type of ["dragover", "drop"] as const) window.addEventListener(type, (e) => e.preventDefault())

const isMeeting = new URLSearchParams(location.search).get("page") === "meeting"

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <MotionConfig reducedMotion="user">
      <Tooltip.Provider delayDuration={400}>
        {isMeeting ? <MeetingPanel /> : <App />}
        <Dialogs />
      </Tooltip.Provider>
    </MotionConfig>
  </StrictMode>
)
