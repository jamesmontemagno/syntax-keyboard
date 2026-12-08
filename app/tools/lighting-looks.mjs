// Ready-made lighting looks for the desktop app: a firmware mode plus brightness (0-5, 5 = brightest), speed (0-7),
// direction (0 forward, 1 reverse) and up to seven colors. LightingRecord.Compose stores them in the pad's record order
// [speed, direction, brightness inverted, color mask, colors]. generate-catalog.mjs turns this list into
// Models/LightingThemes.g.cs.
export const LOOKS = [
  { name: "Amber pulse", about: "A slow Syntax-amber breathe.", mode: 4, brightness: 5, speed: 2, direction: 0, colors: ["#FFB000"] },
  { name: "Code blue", about: "A blue palette flows across the keys as they fill and clear.", mode: 2, brightness: 5, speed: 3, direction: 0, colors: ["#1E90FF"] },
  { name: "Copilot violet", about: "Violet and blue washes flowing left to right.", mode: 2, brightness: 5, speed: 2, direction: 0, colors: ["#7C4DFF", "#2F80FF", "#B388FF"] },
  { name: "Meeting calm", about: "A quiet violet breathe for calls.", mode: 4, brightness: 3, speed: 1, direction: 0, colors: ["#7B61FF"] },
  { name: "Terminal green", about: "A steady green, nothing else.", mode: 1, brightness: 4, speed: 0, direction: 0, colors: ["#33FF66"] },
  { name: "Sunset", about: "Red, orange, pink and purple flowing across.", mode: 2, brightness: 5, speed: 2, direction: 0, colors: ["#FF3B1F", "#FF8A1F", "#FF2D95", "#7A2BFF"] },
  { name: "Aurora", about: "A slow green, cyan and violet palette flows across the keys.", mode: 2, brightness: 4, speed: 1, direction: 0, colors: ["#00E5A0", "#00B8FF", "#7A5CFF"] },
  { name: "Ember", about: "Keys flicker like coals.", mode: 6, brightness: 5, speed: 3, direction: 0, colors: ["#FF4A1C", "#FF8A00", "#FFC400"] },
];
