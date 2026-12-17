import { useReducedMotion } from "motion/react"
import { useEffect, useRef } from "react"
import { listen } from "@/lib/host"
import { cn } from "@/lib/utils"

let visible = true
listen<boolean>("visible", (now) => (visible = now))

const Points = 48

const vertex = `#version 300 es
in vec2 at; void main() { gl_Position = vec4(at, 0., 1.); }`

/**
 * The voice, drawn like the barred feathers on a parakeet's head: rows of scallops inside the outline of a sound wave.
 * Every pixel is either on or off, decided by an 8 x 8 Bayer pattern, so it looks printed and not glossy.
 */
const fragment = `#version 300 es
precision highp float;
uniform vec2 size; uniform float time; uniform float calm; uniform float level[${Points}]; uniform vec3 inner, outer;
out vec4 color;
float b2(vec2 a) { a = floor(a); return fract(a.x / 2. + a.y * a.y * .75); }
float b4(vec2 a) { return b2(.5 * a) * .25 + b2(a); }
float b8(vec2 a) { return b4(.5 * a) * .25 + b2(a); }
void main() {
  vec2 cell = floor(gl_FragCoord.xy);
  float x = cell.x / size.x, y = (cell.y + .5) / size.y * 2. - 1.;
  float away = abs(x - .5) * 2. * float(${Points - 1});
  int i = int(away);
  float voice = mix(level[i], level[min(i + 1, ${Points - 1})], fract(away));
  // At rest the outline drifts like a wing in the wind. The two edges move differently, so it never looks mirrored.
  float side = y > 0. ? 0. : 2.1, wide = size.x / 90.;
  float rest = .40 + .13 * sin(x * wide * 3.1 + time * .50 + side) + .09 * sin(x * wide * 6.7 - time * .73 + side * 1.7) + .05 * sin(x * wide * 14.3 + time * .4 - side);
  float reach = mix(rest, .12 + .86 * voice, calm) * smoothstep(0., .16, x) * smoothstep(1.04, .86, x);
  float inside = 1. - smoothstep(reach * .30, reach + .06, abs(y));
  // Overlapping rows of feathers, each row half a feather further along than the last.
  float row = (cell.y + 6. * sin(x * wide * 2.2 + time * .35)) / 12.;
  float across = fract(cell.x / 20. - time * .12 + mod(floor(row), 2.) * .5) * 2. - 1.;
  float edge = fract(row) - .55 * sqrt(max(0., 1. - across * across));
  float bar = smoothstep(.04, .30, abs(edge));
  float ink = inside * mix(.10, 1., bar);
  if (ink <= b8(cell) + .02) discard;
  color = vec4(mix(outer, inner, smoothstep(.30, .80, inside)), 1.);
}`

const rgb = (hex: string) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255)

export interface PlumageProps {
  /** Reads the loudness right now, from 0 to 1, or null while nobody is being recorded. */
  read: () => number | null
  inner?: string
  outer?: string
  /** Size of one printed dot on screen. */
  dot?: number
  className?: string
}

export function Plumage({ read, inner = "#f2c744", outer = "#6f9a3a", dot = 3, className }: PlumageProps) {
  const canvas = useRef<HTMLCanvasElement>(null)
  const still = useReducedMotion()
  const latest = useRef(read)
  latest.current = read

  useEffect(() => {
    const element = canvas.current!
    const gl = element.getContext("webgl2", { alpha: true, antialias: false, powerPreference: "low-power" })
    if (!gl) return // the page works without its picture
    const program = gl.createProgram()
    for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]] as const) {
      const shader = gl.createShader(type)!
      gl.shaderSource(shader, source)
      gl.compileShader(shader)
      if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(shader))
      gl.attachShader(program, shader)
    }
    gl.linkProgram(program)
    gl.useProgram(program)
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer())
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW)
    gl.enableVertexAttribArray(0)
    gl.bindAttribLocation(program, 0, "at")
    gl.vertexAttribPointer(gl.getAttribLocation(program, "at"), 2, gl.FLOAT, false, 0, 0)
    const at = (name: string) => gl.getUniformLocation(program, name)
    const uniforms = { size: at("size"), time: at("time"), calm: at("calm"), level: at("level") }
    gl.uniform3fv(at("inner"), rgb(inner))
    gl.uniform3fv(at("outer"), rgb(outer))

    const levels = new Float32Array(Points)
    let [frame, drawn, calm, smooth] = [0, 0, 0, 0]

    const draw = (now: number) => {
      frame = requestAnimationFrame(draw)
      if (!visible || now - drawn < 32) return // 30 pictures a second are plenty, and easier on the battery
      drawn = now
      const level = latest.current()
      calm += ((level === null ? 0 : 1) - calm) * 0.12
      smooth += ((level ?? 0) - smooth) * 0.5
      levels.copyWithin(1, 0)
      levels[0] = smooth
      gl.uniform1f(uniforms.time, now / 1000)
      gl.uniform1f(uniforms.calm, calm)
      gl.uniform1fv(uniforms.level, levels)
      gl.drawArrays(gl.TRIANGLES, 0, 3)
    }

    const resize = new ResizeObserver(() => {
      element.width = Math.max(1, Math.round(element.clientWidth / dot))
      element.height = Math.max(1, Math.round(element.clientHeight / dot))
      gl.viewport(0, 0, element.width, element.height)
      gl.uniform2f(uniforms.size, element.width, element.height)
      gl.uniform1f(uniforms.time, 8)
      gl.drawArrays(gl.TRIANGLES, 0, 3)
    })
    resize.observe(element)
    if (!still) frame = requestAnimationFrame(draw)
    return () => {
      cancelAnimationFrame(frame)
      resize.disconnect()
      gl.getExtension("WEBGL_lose_context")?.loseContext()
    }
  }, [inner, outer, dot, still])

  return <canvas ref={canvas} aria-hidden className={cn("[image-rendering:pixelated]", className)} />
}

/** Microphone levels sit in the upper half of the range, so the quiet end is cut off to make movement visible. */
export const loudness = (level: number) => Math.min(1, Math.max(0, (level - 0.22) / 0.5))
