/* ==========================================================================
   Neko video mode — the point cloud.

   A scene that says `points="drawing.svg"` draws that SVG as a cloud of small
   squares, and the squares travel from one scene's drawing to the next: the same
   points, so an aircraft turns from one view to another, and the camera dives
   into one of its parts while the points become that part's drawing.

   The drawings are inlined into the page by the builder (one <svg> per file in
   .nv-points-lib). Here, once, every drawing is sampled into the same number of
   points — outlines along their length, shapes marked `data-fill` on a square
   grid — and every pair of neighbouring scenes is matched point to point. Then
   paint(t) draws the frame at t seconds of the video: a pure function of t, like
   every painter in video-paint.js, so the preview can scrub and `neko render`
   films the same frames.

   What the SVG may carry:
     data-k="key"        groups shapes: shapes that share a key in two drawings
                         morph into each other (a part seen from two sides);
                         "eng-l-fan" belongs to "eng-l" too
     data-w="12.5"       the shape's weight in points, instead of its length
     data-fill           also fill the shape with points, like a section hatch
     data-anchor         not drawn: where the Signal point sits, at its size
     data-label="FAN"    a mono label under the shape once the points settle
     data-label-at       top | bottom (default) | below (under the drawing)
     data-label-row      the row of a `below` label (0, 1, …)
     data-label-for      the key the label measures, when not the shape's own

   The scene attributes (read by the builder, written on the section):
     points              the SVG file
     points-signal       the key the Signal point lands on
     points-label        the label beside the Signal point
     points-dive         a key in the previous drawing to dive into
     points-into         a key in this drawing the previous one shrinks into
     points-style        plain | glow | blueprint (default from the ground)
     points-box          x y w h, the drawing's box in canvas pixels
     points-density      fill density: higher draws a lighter hatch (22)
     points-move         auto | none (appear in place, no travel)
   ========================================================================== */
(function () {
  'use strict';

  var COUNT = 2600, DENSITY = 22, TRAVEL = 2.3;

  function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
  function ease(t) { return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2; }
  function rng(a) {
    return function () {
      a |= 0; a = a + 0x6D2B79F5 | 0;
      var t = Math.imul(a ^ a >>> 15, 1 | a);
      t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
      return ((t ^ t >>> 14) >>> 0) / 4294967296;
    };
  }

  // The three treatments, one per kind of ground: [r, g, b, a].
  var STYLES = {
    plain: { line: [42, 47, 56, 1], fill: [138, 144, 153, 1], sig: [47, 107, 255, 1], text: [17, 20, 24, 1], halo: [244, 244, 242, 1], size: 3.4, glow: 0 },
    glow: { line: [143, 176, 255, 0.75], fill: [47, 107, 255, 0.75], sig: [244, 244, 242, 1], text: [244, 244, 242, 1], halo: [17, 20, 24, 1], size: 4.2, glow: 1 },
    blueprint: { line: [244, 244, 242, 1], fill: [244, 244, 242, 0.45], sig: [244, 244, 242, 1], text: [244, 244, 242, 1], halo: [0, 41, 231, 1], size: 3.4, glow: 0 }
  };
  function styleFor(el) {
    var named = (el.getAttribute('data-points-style') || '').toLowerCase();
    if (STYLES[named]) return named;
    var ground = (el.getAttribute('data-ground') || '').toLowerCase();
    if (ground === 'ink' || ground === 'slate') return 'glow';
    if (ground === 'deep') return 'blueprint';
    return 'plain';
  }
  function mix(a, b, k) { return [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k, a[3] + (b[3] - a[3]) * k]; }
  function rgba(c, alpha) { return 'rgba(' + Math.round(c[0]) + ',' + Math.round(c[1]) + ',' + Math.round(c[2]) + ',' + (c[3] * alpha).toFixed(3) + ')'; }

  // ---------------------------------------------------------------- SVG to points

  function sample(svg, box, n, seed, density) {
    svg.setAttribute('width', '10'); svg.setAttribute('height', '10');
    var vb = svg.viewBox && svg.viewBox.baseVal && svg.viewBox.baseVal.width ? svg.viewBox.baseVal : svg.getBBox();
    var sc = Math.min(box.w / vb.width, box.h / vb.height);
    var ox = box.x + (box.w - vb.width * sc) / 2 - vb.x * sc, oy = box.y + (box.h - vb.height * sc) / 2 - vb.y * sc;
    var R = rng(seed), parts = [], anchor = null, labels = [];
    var shapes = svg.querySelectorAll('path, circle, ellipse, rect, line, polyline, polygon');
    for (var s = 0; s < shapes.length; s++) {
      var el = shapes[s], k = el.getAttribute('data-k') || '';
      if (el.hasAttribute('data-anchor')) {
        var a = el.getBBox();
        anchor = { x: ox + (a.x + a.width / 2) * sc, y: oy + (a.y + a.height / 2) * sc, s: Math.max(8, a.width * sc) };
        continue;
      }
      if (el.hasAttribute('data-label')) labels.push({ k: el.getAttribute('data-label-for') || k || ('#' + s), text: el.getAttribute('data-label'), at: el.getAttribute('data-label-at') || 'bottom', row: parseFloat(el.getAttribute('data-label-row')) || 0 });
      if (!k) { k = '#' + s; el.setAttribute('data-k', k); }
      var len = el.getTotalLength ? el.getTotalLength() : 0;
      var w = parseFloat(el.getAttribute('data-w'));
      if (len > 0) parts.push({ el: el, k: k, fill: false, len: len, w: isNaN(w) ? len * sc : w });
      if (el.hasAttribute('data-fill')) {
        var b = el.getBBox(), hit = 0;
        for (var i = 0; i < 500; i++) if (el.isPointInFill(new DOMPoint(b.x + R() * b.width, b.y + R() * b.height))) hit++;
        var area = hit / 500 * b.width * b.height;
        if (area > 0) parts.push({ el: el, k: k, fill: true, len: len, b: b, area: area, w: area * sc * sc / density });
      }
    }
    var total = 0, given = 0;
    parts.forEach(function (p) { total += p.w; });
    parts.forEach(function (p) { var e = total > 0 ? n * p.w / total : 0; p.n = Math.floor(e); p.r = e - p.n; given += p.n; });
    parts.slice().sort(function (p, q) { return q.r - p.r; }).slice(0, Math.max(0, n - given)).forEach(function (p) { p.n++; });

    var X = new Float32Array(n), Y = new Float32Array(n), C = new Uint8Array(n), U = new Float32Array(n), K = new Array(n), m = 0;
    function put(x, y, k, u, c) { if (m >= n) return; X[m] = ox + x * sc; Y[m] = oy + y * sc; K[m] = k; U[m] = u; C[m] = c; m++; }
    parts.forEach(function (p) {
      if (!p.n) return;
      if (!p.fill) {
        for (var j = 0; j < p.n; j++) { var u = (j + 0.5) / p.n, q = p.el.getPointAtLength(u * p.len); put(q.x, q.y, p.k, u, 0); }
        return;
      }
      var b = p.b, sp = Math.sqrt(p.area / p.n), G = [];
      for (var it = 0; it < 10; it++) {
        G = [];
        for (var gy = Math.ceil(b.y / sp) * sp; gy <= b.y + b.height; gy += sp)
          for (var gx = Math.ceil(b.x / sp) * sp; gx <= b.x + b.width; gx += sp)
            if (p.el.isPointInFill(new DOMPoint(gx, gy))) G.push([gx, gy]);
        if (G.length >= p.n) break;
        sp *= 0.95;
      }
      for (var i2 = G.length - 1; i2 > 0; i2--) { var r = Math.floor(R() * (i2 + 1)), tmp = G[i2]; G[i2] = G[r]; G[r] = tmp; }
      G = G.slice(0, p.n);
      while (G.length < p.n) { var q2 = p.len > 0 ? p.el.getPointAtLength(R() * p.len) : { x: p.b.x + R() * p.b.width, y: p.b.y + R() * p.b.height }; G.push([q2.x, q2.y]); }
      G.sort(function (a, c) { return a[1] - c[1] || a[0] - c[0]; });
      G.forEach(function (g, j) { put(g[0], g[1], p.k, j / p.n, 1); });
    });
    // A drawing with nothing to sample: the points rest on the box's centre.
    while (m < n) put((box.x + box.w / 2 - ox) / sc, (box.y + box.h / 2 - oy) / sc, '', 0, 0);
    return { X: X, Y: Y, C: C, U: U, K: K, anchor: anchor, labels: labels };
  }

  function hilbert(x, y) {
    var d = 0;
    for (var s = 512; s > 0; s >>= 1) {
      var rx = (x & s) > 0 ? 1 : 0, ry = (y & s) > 0 ? 1 : 0;
      d += s * s * ((3 * rx) ^ ry);
      if (ry === 0) { if (rx === 1) { x = 1023 - x; y = 1023 - y; } var t = x; x = y; y = t; }
    }
    return d;
  }

  function keyed(k, pre) { return pre === '*' || k === pre || (k && k.indexOf(pre + '-') === 0); }
  function bbox(X, Y, K, pre) {
    var x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9, c = 0;
    for (var i = 0; i < X.length; i++) if (keyed(K[i], pre)) { c++; if (X[i] < x0) x0 = X[i]; if (Y[i] < y0) y0 = Y[i]; if (X[i] > x1) x1 = X[i]; if (Y[i] > y1) y1 = Y[i]; }
    return c ? { x: x0, y: y0, w: Math.max(1, x1 - x0), h: Math.max(1, y1 - y0), cx: (x0 + x1) / 2, cy: (y0 + y1) / 2 } : null;
  }

  // ---------------------------------------------------------------- the model

  function boxOf(el, W, H) {
    var v = (el.getAttribute('data-points-box') || '').trim().split(/[\s,]+/).map(parseFloat);
    if (v.length === 4 && v.every(function (n) { return !isNaN(n); })) return { x: v[0], y: v[1], w: v[2], h: v[3] };
    return H > W ? { x: W * 0.08, y: H * 0.47, w: W * 0.84, h: H * 0.4 } : { x: W * 0.4167, y: H * 0.157, w: W * 0.533, h: H * 0.7 };
  }

  function create(stage, scenes, W, H) {
    var lib = document.querySelector('.nv-points-lib');
    if (!lib) return null;
    var canvas = stage.querySelector('.nv-points');
    if (!canvas) return null;
    var frames = [], any = false;
    var hq = function (x, y) { return hilbert(clamp(Math.round(x / W * 1023), 0, 1023), clamp(Math.round(y / H * 1023), 0, 1023)); };

    scenes.forEach(function (scene, index) {
      var el = scene.el, src = el.getAttribute('data-points');
      if (src === null) { frames.push(null); return; }
      var svg = lib.querySelector('[data-points-src="' + src + '"] svg');
      if (!svg) { frames.push(null); return; }
      any = true;
      var box = boxOf(el, W, H);
      var density = parseFloat(el.getAttribute('data-points-density')) || DENSITY;
      var d = sample(svg, box, COUNT, 7 + index * 31, density);
      var all = bbox(d.X, d.Y, d.K, '*') || { x: box.x, y: box.y, w: box.w, h: box.h, cx: box.x + box.w / 2, cy: box.y + box.h / 2 };
      var key = el.getAttribute('data-points-signal');
      var sp = d.anchor;
      if (!sp && key) { var sb = bbox(d.X, d.Y, d.K, key); if (sb) sp = { x: sb.cx, y: sb.cy, s: 14 }; }
      var labels = d.labels.map(function (l) {
        var b = bbox(d.X, d.Y, d.K, l.k);
        if (!b) return null;
        if (l.at === 'top') return { text: l.text, x: b.cx, y: b.y - 26, align: 'center' };
        if (l.at === 'below') return { text: l.text, x: b.cx, y: all.y + all.h + 44 + l.row * 32, align: 'center' };
        return { text: l.text, x: b.cx, y: b.y + b.h + 34, align: 'center' };
      }).filter(Boolean);
      var order = [];
      for (var i = 0; i < COUNT; i++) order.push([hq(d.X[i], d.Y[i]), i]);
      order.sort(function (a, b) { return a[0] - b[0]; });
      var rank = new Float32Array(COUNT);
      order.forEach(function (o, r) { rank[o[1]] = r / COUNT; });
      frames.push({
        index: index, scene: scene, d: d, all: all, sp: sp, rank: rank,
        labels: labels, style: styleFor(el), label: el.getAttribute('data-points-label') || '',
        dive: el.getAttribute('data-points-dive'), into: el.getAttribute('data-points-into'),
        still: (el.getAttribute('data-points-move') || '').toLowerCase() === 'none',
        travel: Math.max(0.6, Math.min(TRAVEL, scene.duration - 0.3)),
        from: null
      });
    });
    if (!any) return null;
    frames.scenes = scenes;

    // Match every drawing with the one before it.
    frames.forEach(function (f, j) {
      if (!f) return;
      var prev = j > 0 ? frames[j - 1] : null;
      f.from = prev && !f.still ? link(prev, f, hq, j) : (f.still ? null : burst(f, j));
    });

    var api = { paint: function (t, ratio) { paint(canvas, frames, t, W, H, ratio); } };
    return api;
  }

  // The points of the previous drawing, each sent to one of this drawing's: shapes
  // that share a key go to each other in order along their length; the rest are
  // matched in Hilbert order, so neighbours travel together. A dive zooms the old
  // drawing into one of its parts on the way; an `into` shrinks it into a part of
  // the new one.
  function link(prev, f, hq, j) {
    var A = prev.d, B = f.d, n = COUNT, cam = null;
    if (f.dive) {
      var b = bbox(A.X, A.Y, A.K, f.dive);
      if (b) {
        var Z = clamp(0.8 * Math.min(f.all.w / b.w, f.all.h / b.h), 1.5, 8);
        cam = { cx: b.cx, cy: b.cy, z: Z, tx: f.all.cx, ty: f.all.cy };
      }
    } else if (f.into) {
      var a = prev.all, tb = bbox(B.X, B.Y, B.K, f.into);
      if (tb) cam = { cx: a.cx, cy: a.cy, z: Math.min(tb.w / a.w, tb.h / a.h), tx: tb.cx, ty: tb.cy };
    }
    var pair = new Int32Array(n), used = new Uint8Array(n), taken = new Uint8Array(n);
    if (!cam) {
      var groupsA = {}, groupsB = {};
      for (var i = 0; i < n; i++) {
        if (A.K[i]) (groupsA[A.K[i]] = groupsA[A.K[i]] || []).push(i);
        if (B.K[i]) (groupsB[B.K[i]] = groupsB[B.K[i]] || []).push(i);
      }
      Object.keys(groupsA).forEach(function (k) {
        var ga = groupsA[k], gb = groupsB[k];
        if (!gb || k.charAt(0) === '#') return;
        ga.sort(function (p, q) { return A.U[p] - A.U[q]; });
        gb.sort(function (p, q) { return B.U[p] - B.U[q]; });
        var m = Math.min(ga.length, gb.length);
        for (var j2 = 0; j2 < m; j2++) {
          var pi = ga[Math.floor(j2 * ga.length / m)], ti = gb[Math.floor(j2 * gb.length / m)];
          if (used[pi] || taken[ti]) continue;
          pair[pi] = ti; used[pi] = 1; taken[ti] = 1;
        }
      });
    }
    var P = [], Q = [];
    for (var i2 = 0; i2 < n; i2++) {
      if (!used[i2]) { var c = camAt(cam, A.X[i2], A.Y[i2], 1); P.push([hq(c[0], c[1]), i2]); }
      if (!taken[i2]) Q.push([hq(B.X[i2], B.Y[i2]), i2]);
    }
    P.sort(function (p, q) { return p[0] - q[0]; });
    Q.sort(function (p, q) { return p[0] - q[0]; });
    for (var r = 0; r < P.length && r < Q.length; r++) pair[P[r][1]] = Q[r][1];
    var R = rng(j * 97 + 3), delay = new Float32Array(n);
    for (var i3 = 0; i3 < n; i3++) delay[i3] = 0.26 * f.rank[pair[i3]] + 0.1 * R();
    return { X: A.X, Y: A.Y, C: A.C, pair: pair, delay: delay, cam: cam, sp: prev.sp, style: prev.style, alpha: 1 };
  }

  // A drawing with nothing before it grows out of its own Signal point.
  function burst(f, j) {
    var n = COUNT, X = new Float32Array(n), Y = new Float32Array(n), pair = new Int32Array(n), delay = new Float32Array(n);
    var o = f.sp || { x: f.all.cx, y: f.all.cy, s: 14 }, R = rng(j * 131 + 5);
    for (var i = 0; i < n; i++) { X[i] = o.x; Y[i] = o.y; pair[i] = i; delay[i] = 0.26 * f.rank[i] + 0.1 * R(); }
    return { X: X, Y: Y, C: f.d.C, pair: pair, delay: delay, cam: null, sp: { x: o.x, y: o.y, s: 2 }, style: f.style, alpha: 0 };
  }

  function camAt(cam, x, y, g) {
    if (!cam) return [x, y];
    return [(x - cam.cx) * (1 + (cam.z - 1) * g) + cam.cx + (cam.tx - cam.cx) * g, (y - cam.cy) * (1 + (cam.z - 1) * g) + cam.cy + (cam.ty - cam.cy) * g];
  }

  // ---------------------------------------------------------------- painting

  var PX = null, PY = null, PC = null;

  function paint(canvas, frames, t, W, H, ratio) {
    var cw = Math.round(W * ratio), ch = Math.round(H * ratio);
    if (canvas.width !== cw || canvas.height !== ch) { canvas.width = cw; canvas.height = ch; }
    var ctx = canvas.getContext('2d');
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.globalCompositeOperation = 'source-over';
    ctx.globalAlpha = 1;
    ctx.clearRect(0, 0, cw, ch);
    ctx.setTransform(ratio, 0, 0, ratio, 0, 0);

    // The scene on top at t: the last one that has started.
    var cur = -1;
    for (var i = 0; i < frames.scenes.length; i++) if (t >= frames.scenes[i].start) cur = i;
    if (cur < 0) return;
    var f = frames[cur];
    var scene = f ? f.scene : null;

    if (!f) {
      // A scene without points: the drawing before it fades out under its transition.
      var prev = cur > 0 ? frames[cur - 1] : null;
      var s = sceneOf(frames, cur);
      if (!prev || !s) return;
      var q = s.tdur > 0 ? clamp((t - s.start) / s.tdur, 0, 1) : 1;
      if (q >= 1) return;
      draw(ctx, prev.d.X, prev.d.Y, prev.d.C, STYLES[prev.style], STYLES[prev.style], 0, 1 - q, prev.sp, null);
      return;
    }

    var lt = t - scene.start;
    var k = scene.tdur > 0 ? clamp(lt / scene.tdur, 0, 1) : 1;
    var A = f.from, B = f.d, n = COUNT;
    if (!PX) { PX = new Float32Array(n); PY = new Float32Array(n); PC = new Uint8Array(n); }
    var p = A ? clamp(lt / f.travel, 0, 1) : 1;
    var styleA = STYLES[A ? A.style : f.style], styleB = STYLES[f.style];
    var alpha = 1;

    if (A && p < 1) {
      var g = ease(clamp(p / 0.8, 0, 1));
      for (var j = 0; j < n; j++) {
        var c = camAt(A.cam, A.X[j], A.Y[j], g), to = A.pair[j];
        var e = ease(clamp((p - A.delay[j]) / 0.62, 0, 1));
        PX[j] = c[0] + (B.X[to] - c[0]) * e;
        PY[j] = c[1] + (B.Y[to] - c[1]) * e;
        PC[j] = p > A.delay[j] + 0.31 ? B.C[to] : A.C[j];
      }
      alpha = A.alpha + (1 - A.alpha) * clamp(p * 4, 0, 1);
      var sa = A.sp || { x: f.all.cx, y: f.all.cy, s: 0 }, sb = f.sp || sa;
      var sc = camAt(A.cam, sa.x, sa.y, g), sq = ease(clamp((p - 0.12) / 0.7, 0, 1));
      var sig = { x: sc[0] + (sb.x - sc[0]) * sq, y: sc[1] + (sb.y - sc[1]) * sq, s: sa.s + (sb.s - sa.s) * sq };
      if (!f.sp && !A.sp) sig = null;
      draw(ctx, PX, PY, PC, styleA, styleB, k, alpha, sig, null);
      return;
    }

    // Settled: the drawing, its labels once the points have arrived.
    var la = A ? clamp((lt - f.travel) / 0.45, 0, 1) : clamp(lt / 0.45, 0, 1);
    // A still scene fades in with its transition when the one before has no points.
    if (!A && f.still && (cur === 0 || !frames[cur - 1])) alpha = k;
    draw(ctx, B.X, B.Y, B.C, styleA, styleB, k, alpha, f.sp, { f: f, a: la });
  }

  function sceneOf(frames, i) { return frames.scenes[i] || null; }

  function draw(ctx, X, Y, C, sa, sb, k, alpha, sig, labels) {
    var line = mix(sa.line, sb.line, k), fill = mix(sa.fill, sb.fill, k), sgc = mix(sa.sig, sb.sig, k);
    var size = sa.size + (sb.size - sa.size) * k;
    var glow = k < 0.5 ? sa.glow : sb.glow;
    ctx.globalCompositeOperation = glow ? 'lighter' : 'source-over';
    for (var pass = 1; pass >= 0; pass--) {
      ctx.fillStyle = rgba(pass ? fill : line, alpha);
      var z = pass ? size * 0.9 : size, hz = z / 2;
      for (var i = 0; i < X.length; i++) if (C[i] === pass) ctx.fillRect(X[i] - hz, Y[i] - hz, z, z);
    }
    ctx.globalCompositeOperation = 'source-over';
    var text = mix(sa.text, sb.text, k), halo = mix(sa.halo, sb.halo, k);
    if (labels && labels.a > 0) {
      var f = labels.f, la = labels.a * alpha;
      ctx.font = '400 20px ' + monoFont();
      if ('letterSpacing' in ctx) ctx.letterSpacing = '1.6px';
      f.labels.forEach(function (l) { label(ctx, l.text, l.x, l.y, l.align, la, text, halo); });
      if (f.label && sig) {
        var up = sig.y > 300, dx = sig.x > ctx.canvas.width / (ctx.getTransform().a || 1) - 360 ? -1 : 1;
        var ex = sig.x + dx * 44, ey = sig.y + (up ? -44 : 44);
        ctx.globalAlpha = la;
        ctx.strokeStyle = rgba(text, 1);
        ctx.lineWidth = 1.5;
        ctx.beginPath(); ctx.moveTo(sig.x + dx * 11, sig.y + (up ? -11 : 11)); ctx.lineTo(ex, ey); ctx.lineTo(ex + dx * 24, ey); ctx.stroke();
        ctx.font = '500 22px ' + monoFont();
        label(ctx, f.label, ex + dx * 34, ey, dx > 0 ? 'left' : 'right', la, text, halo);
      }
      if ('letterSpacing' in ctx) ctx.letterSpacing = '0px';
    }
    if (sig && sig.s > 0) {
      ctx.globalAlpha = alpha;
      ctx.fillStyle = rgba(sgc, 1);
      ctx.fillRect(sig.x - sig.s / 2, sig.y - sig.s / 2, sig.s, sig.s);
    }
    ctx.globalAlpha = 1;
  }

  function label(ctx, text, x, y, align, alpha, color, halo) {
    ctx.globalAlpha = alpha;
    ctx.textAlign = align; ctx.textBaseline = 'middle';
    ctx.lineJoin = 'round';
    ctx.lineWidth = 8; ctx.strokeStyle = rgba(halo, 1); ctx.strokeText(text, x, y);
    ctx.fillStyle = rgba(color, 1); ctx.fillText(text, x, y);
    ctx.globalAlpha = 1;
  }

  var mono = null;
  function monoFont() {
    if (mono) return mono;
    var v = getComputedStyle(document.body).getPropertyValue('--nv-font-mono').trim();
    mono = v || '"Geist Mono", ui-monospace, monospace';
    return mono;
  }

  window.nekoVideoPoints = { create: create };
})();
