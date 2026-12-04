---
title: From the aircraft to one screw
description: The point cloud sample, in the curiosity theme — ten SVG drawings, one cloud of 2,600 points travelling between them, from an aircraft down to a single screw and its records.
video:
  theme: curiosity
  size: 1920x1080
  fps: 30
  transition: fade
  back: /videos/point-clouds
---

--- {points="points/aircraft-iso.svg" points-signal="eng-l" points-label="ENGINE 1" eyebrow="Use case · Aircraft part numbers"}

## Every aircraft is a list of parts.

Follow one of them, from the airframe down to a single screw.

--- {points="points/aircraft-side.svg" points-signal="eng-l" points-label="ENGINE 1" eyebrow="Airframe · Side view"}

## An aircraft is an assembly tree.

Fuselage, wings, stabilizers, two engines. Each branch splits into modules, parts and fasteners, each with its own number.

--- {points="points/aircraft-top.svg" points-signal="eng-l" points-label="ENGINE 1" eyebrow="Airframe · Top view"}

## One tree, kept in five systems.

PLM holds it as designed, ERP as bought, MRO as maintained. Supplier notices and field reports sit somewhere else again.

--- {ground="ink" points="points/engine.svg" points-dive="eng-l" points-signal="fan" points-label="FAN MODULE" eyebrow="Engine 1 · ESN 7790-12"}

## One engine, thousands of parts.

Modules are swapped on condition. The engine on the wing today is not quite the one that left the factory.

--- {ground="ink" points="points/fan.svg" points-dive="fan" points-signal="blade0" points-label="BLADE · SN 1JX482" eyebrow="Fan module · PN 340-112-501"}

## Tracked by serial, not just by number.

Two blades can share a part number and live different lives: cycles flown, repairs made, limits left.

--- {ground="ink" points="points/blade.svg" points-dive="blade0" points-signal="root" points-label="ROOT · RETAINER" eyebrow="Fan blade · SN 1JX482"}

## A blade carries its own history.

Its records point to the retainer that holds it. The retainer's records point to its screws.

--- {ground="ink" points="points/retainer.svg" points-dive="root" points-signal="screw0" points-label="SCREW · MS24694-S54" eyebrow="Blade retainer · PN 340-118-02"}

## Standard parts cross every fleet.

The same screw sits in thousands of assemblies. A change to its spec reaches every one of them.

--- {ground="ink" points="points/screw.svg" points-dive="screw0" points-signal="head" points-label="MS24694-S54" eyebrow="Standard part · MS24694-S54"}

## One screw, seven records.

A BOM line, a purchase order, a supplier notice, an engineering change order, two maintenance logs and a field report.

--- {ground="deep" points="points/graph.svg" points-into="hub" points-signal="hub" eyebrow="Context graph"}

## Connected, the screw answers.

Ask which aircraft carry the affected batch, and the answer cites its records.

--- {layout="closing" points="points/mark.svg" points-box="1180 230 560 560" points-density="4" eyebrow="Part numbers and serials are illustrative"}

## Ask about any part. Get its records.
