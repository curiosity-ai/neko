---
name: video-points
description: Draw a video scene's SVG as a point cloud whose points travel to the next scene's drawing (`points="drawing.svg"` on a `---` scene separator) — keyed shapes (`data-k`) morph between views of one object, `points-dive` zooms into a part of the previous drawing, `points-into` gathers it into a part of the next, the Signal point lands on `points-signal` with a `points-label`, and the ground picks the treatment (paper plain, ink glow, deep blueprint). Use when a video should show an object turning, zooming from a whole into ever smaller parts, or a drawing becoming a diagram, and when preparing SVGs for it.
---

# Point clouds in a video

A scene with `points="file.svg"` draws that SVG as 2,600 small squares on the
right of the frame; its words keep the left. The next scene with `points`
**moves the same points** to its own drawing: nothing cuts. Every frame is a
function of the video's time, so `neko render` films it.

```markdown
--- {points="art/aircraft-iso.svg" points-signal="eng-l" points-label="ENGINE 1" eyebrow="Airframe"}

## Every aircraft is a list of parts.

--- {points="art/aircraft-side.svg" points-signal="eng-l" points-label="ENGINE 1"}

## An aircraft is an assembly tree.

--- {ground="ink" points="art/engine.svg" points-dive="eng-l" points-signal="fan" points-label="FAN MODULE"}

## One engine, thousands of parts.

--- {ground="deep" points="art/graph.svg" points-into="hub" points-signal="hub"}

## Connected, the screw answers.
```

## Scene attributes

| Attribute | Meaning |
| --- | --- |
| `points` | SVG file, relative to the video (or `/` from the site root). |
| `points-signal` | Key (`data-k`) the Signal point lands on. |
| `points-label` | Mono label on a leader beside the Signal point. |
| `points-dive` | Key in the **previous** drawing to zoom into while it becomes this one. |
| `points-into` | Key in **this** drawing the previous one shrinks into. |
| `points-style` | `plain` \| `glow` \| `blueprint`; default from the ground. |
| `points-box` | `x y w h` in canvas pixels (default: right 53% of a landscape frame). |
| `points-density` | Fill hatch density, higher is lighter (22). |
| `points-move` | `none`: appear in place, no travel in. |

Travel takes 2.3 s from the cut; a points scene lasts at least 5 s. The first
points scene grows out of its Signal point; a following scene without points
fades the cloud out. `transition: fade` suits a points video best: the words
change while the drawing stays put.

## Grounds

`paper`/`stone` → plain (slate outlines, ash hatches, Signal blue).
`ink`/`slate` → glow (blue points added together, Signal paper).
`deep` → blueprint (paper points on a 40 px grid, Signal paper).

## Preparing the SVG

- Every `path`, `circle`, `ellipse`, `rect`, `line`, `polyline`, `polygon` is
  sampled along its outline, in proportion to its length. Strokes and colors in
  the file are ignored. Keep text out; use `data-label`.
- `data-k="name"`: a key. Shapes with the same key in two drawings morph into
  each other in order along their length, which is how an object turns between
  views. `eng-l` also covers `eng-l-fan`, `eng-l-r1`.
- `data-fill="true"`: also hatch the shape's inside on a square grid.
- `data-w="12.5"`: the shape's weight in points instead of its length. Give the
  same weights in every view of one object (e.g. its 3D edge lengths), so each
  part keeps its share of points as it turns.
- `data-anchor="true"`: not drawn; the Signal point sits here at this size.
- `data-label="FAN"` (+ `data-label-at="top|bottom|below"`, `data-label-row`,
  `data-label-for="key"`): a mono label once the points settle.
- Views of one object: generate them from one model (project the same 3D edges
  to iso, side and top) so the keys and weights match.

## Tips

- One idea per drawing; a drawing that needs more than ~10 labels is two scenes.
- Dive from a part that is small in its drawing into a drawing of that part:
  the zoom reads as going inside.
- Keep the Signal on the thing the story follows, scene after scene.
