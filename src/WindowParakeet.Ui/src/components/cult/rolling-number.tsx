// From Cult UI (https://www.cult-ui.com), MIT License, Copyright (c) 2023 Jordan-Gilliam. Changed to count up when it first appears.
import { useEffect } from "react"
import { motion, useSpring, useTransform } from "motion/react"

export function RollingNumber({ value, format = (n: number) => n.toLocaleString() }: { value: number; format?: (value: number) => string }) {
  const spring = useSpring(0, { mass: 0.8, stiffness: 75, damping: 18 })
  const display = useTransform(spring, (current) => format(Math.round(current)))
  useEffect(() => spring.set(value), [spring, value])
  return (
    <>
      <span className="sr-only">{format(value)}</span>
      <motion.span aria-hidden>{display}</motion.span>
    </>
  )
}
