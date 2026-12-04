---
title: Point clouds
label: Point clouds
description: Draw a scene's SVG as a cloud of small squares and let the same points travel from one drawing to the next — turn a part between views, dive into one of its pieces, gather a drawing into a node.
order: 6
icon: sparkles
---

# Point clouds

A scene that says `points="drawing.svg"` draws that SVG as a cloud of small
squares. The next scene with `points` does not cut to its drawing: the same
points travel there. Shapes that share a name morph into each other, so a part
turns from one view to another; the camera can dive into one piece while its
points become the next drawing; a whole drawing can gather into one node of the
next.

[!video src="/videos/assets/point-cloud.mp4" poster="/videos/assets/point-cloud-poster.jpg" link="/videos/samples/point-cloud" title="From the aircraft to one screw" description="The sample: ten SVG drawings and one cloud of 2,600 points, from an aircraft turning between three views, into an engine, a fan, a blade, its retainer and a screw, and out to the records the screw is linked to. Paper, ink and deep blue grounds show the three treatments."]

## A scene with points

```markdown
--- {points="art/aircraft-side.svg" points-signal="eng-l" points-label="ENGINE 1"}

## An aircraft is an assembly tree.

Fuselage, wings, stabilizers, two engines.

--- {ground="ink" points="art/engine.svg" points-dive="eng-l" points-signal="fan" points-label="FAN MODULE"}

## One engine, thousands of parts.
```

The words keep the left of the frame and the drawing takes the right. Every
drawing is sampled into the same 2,600 points, so nothing appears or vanishes
between two scenes: each point goes somewhere. The cloud travels for 2.3
seconds from the cut, and a scene with points lasts at least five seconds, so
the drawing it lands on holds for a while. Labels fade in once the points have
arrived.

The first scene with points grows its drawing out of its Signal point. A scene
without points after one with them fades the cloud out under its transition.

| Attribute | What it does |
| --- | --- |
| `points` | The SVG file, relative to the video or from the site root. Inlined into the page once, however many scenes use it. |
| `points-signal` | The key (`data-k`) the Signal point lands on. It travels with the points from the previous scene's. |
| `points-label` | A mono label beside the Signal point, on a short leader line. |
| `points-dive` | A key in the **previous** drawing: the camera zooms into it while its points become this drawing. |
| `points-into` | A key in **this** drawing: the whole previous drawing shrinks into it. |
| `points-style` | `plain`, `glow` or `blueprint`. Without it, the scene's ground decides (below). |
| `points-box` | `x y w h` in canvas pixels: where the drawing sits. Default: the right 53% of the frame (the lower part of a vertical video). |
| `points-density` | How densely `data-fill` shapes are hatched: higher is lighter. Default `22`. |
| `points-move` | `none`: the drawing appears in place with the scene, nothing travels into it. |

Without `points-dive` or `points-into`, shapes that share a key in both drawings
go to each other in order along their length, and every other point is matched
in Hilbert order, so neighbours travel together.

## Preparing the SVG

Any SVG works: every `path`, `circle`, `ellipse`, `rect`, `line`, `polyline` and
`polygon` is sampled along its outline, in proportion to its length. A few
attributes tell the cloud more:

| On a shape | What it does |
| --- | --- |
| `data-k="eng-l"` | Its key. Two drawings that both have `eng-l` morph it into itself. A key also names every key under it: `eng-l` covers `eng-l-fan` and `eng-l-r1`. |
| `data-fill="true"` | Also fill the shape with points on a square grid, like the hatch of a section. |
| `data-w="12.5"` | Its weight in points, instead of its length. Use the same weights in every view of one object, so a part keeps its share of the points as it turns. |
| `data-anchor="true"` | Not drawn: the Signal point sits here, at this shape's size. The sample's last scene uses it to put the mark's escaped square in Signal. |
| `data-label="FAN"` | A label under the shape. `data-label-at="top"` puts it above, `below` under the whole drawing, in rows (`data-label-row="1"`). `data-label-for` measures another key. |

Strokes, fills and styles in the file are ignored: the theme colors the points.
Draw the outlines you want to see, and keep text out of the SVG; use
`data-label` instead.

## Three treatments

The ground of the scene picks how the points look, so one video can move
between them and the cloud crossfades with the transition.

| Ground | Treatment |
| --- | --- |
| `paper`, `stone` | **plain**: outlines in slate, hatches in ash, the Signal point blue. |
| `ink`, `slate` | **glow**: blue points added together, so dense places light up; the Signal point turns paper. |
| `deep` | **blueprint**: paper points over a 40 px grid; the Signal point turns paper, since blue would not read on blue. |

## Rendering

The cloud is painted on one canvas over every scene, from the video's clock:
the drawings are sampled once when the page loads, with seeded randomness, and
every frame is a function of the time alone. `neko render` films it like any
other scene, and the preview scrubs it backwards and forwards.
