// Synapse face: a quiet line drawing whose mood follows what the system is doing.
//
// Everything is drawn with the 2D canvas as outline: a round outline in one colour per mood over
// a faint wash, a few arcs circling it, two line eyes and a one-line mouth. No fills, no cheeks,
// no brows. No framework dependency: the web app wraps this, the PC and Android clients run this
// same file in a web view.
//
//   const face = createFace(element, { mood: 'idle' });  // keepAlives: false stops random flourishes
//   face.setMood('thinking');
//   face.setLevel(0.6);        // voice/typing intensity, 0..1 (listening, speaking)
//   face.play('hop');          // a one-off keep-alive flourish
//   face.destroy();
//
// Motion follows the principles of animation:
//   slow in and slow out   values move on springs: they start gently, settle gently
//   follow-through         shapes and size overshoot a little before they settle,
//                          and the features trail the outline like a looser part of it
//   arcs                   the gaze moves faster across than up and down, so it curves
//   squash and stretch     the outline deforms with its area kept, anchored at its base
//   anticipation           every mood change opens with a small gathering move, and
//                          keep-alives crouch before jumping or wind back before spinning
//   pose to pose           keep-alives are keyed poses joined by a smooth curve
//   secondary action       breathing, blinks on big glances, the circling arcs
//   timing                 each mood has its own tempo (sleepy is slow, happy is snappy)
//   staging                one action at a time: flourishes wait for a mood to settle

import { MOODS, KEEP_ALIVES, DEFAULT_MOOD } from './moods.js';

const TAU = Math.PI * 2;
const BODY_RADIUS = 0.58; // in canvas units: 1 = half the shorter side of the canvas
const FEATURE = 1.5;      // the eyes and mouth are this much larger than their radius fractions
const MOUTH = 0.8;        // and the mouth is kept a little smaller than the eyes suggest
const POSE = 0.75;        // keep-alive moves (hops, squashes) are played at this share, to stay calm

const COLOUR_KEYS = ['hue', 'spread', 'sat', 'ring', 'glow', 'core', 'wobble', 'speed', 'fill', 'comet', 'dim'];
const EYE_KEYS = ['w', 'h', 'gap', 'y', 'smile', 'tiltL', 'tiltR', 'sizeL', 'sizeR', 'mCurve', 'mOpen', 'mW', 'mY'];

// Spring tuning: k is stiffness (how fast), z is damping (1 = no overshoot, lower
// overshoots more before settling).
const SPRING = {
  colour: { k: 22, z: 1 },      // colour and light: slow in, slow out, no overshoot
  size:   { k: 140, z: 0.45 },  // the body's size pops a little past its target
  eyes:   { k: 170, z: 0.55 },  // feature shapes overshoot and settle
  tilt:   { k: 90, z: 0.5 },
  lookX:  { k: 130, z: 0.7 },   // across faster than up/down, so the gaze travels on an arc
  lookY:  { k: 70, z: 0.7 },
  lag:    { k: 110, z: 0.3 },   // features trail the body and wobble back into place
};

export function createFace(container, options = {}) {
  const reduceMotion = options.reduceMotion ??
    (typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches);
  const motion = reduceMotion ? 0.3 : 1;

  container.style.position ||= 'relative';
  const canvas = layer(container);
  const ctx = canvas.getContext('2d');

  let mood = MOODS[options.mood] ? options.mood : DEFAULT_MOOD;
  let holdTimer = null;

  // Every animated value lives on a spring.
  const springs = {};
  const start = { ...MOODS[mood].orb, ...MOODS[mood].eyes, tilt: 0, sparkle: 0 };
  for (const [k, x] of Object.entries(start)) springs[k] = { x, v: 0 };
  const look = { x: { x: 0, v: 0 }, y: { x: 0, v: 0 } };
  const lag = { x: { x: 0, v: 0 }, y: { x: 0, v: 0 } };
  let level = 0, levelTarget = 0;

  // Behaviour state.
  let time = 0, phase = 0, cometAngle = 0;
  let lookTarget = { x: 0, y: 0 }, nextGlance = 0;
  let blinkAt = 1.5, blinkStart = -1, doubleBlink = false;
  let pointer = null, pointerAt = -10;
  let flourish = null, nextFlourish = 2, lastFlourish = null, spun = 0;
  let prevBody = null;

  function setMood(name, { hold = true } = {}) {
    if (!MOODS[name]) throw new Error(`Unknown mood: ${name}`);
    clearTimeout(holdTimer);
    const changed = name !== mood;
    mood = name;
    const b = MOODS[name].behaviour;
    nextGlance = time;
    if (b.blink) blinkAt = time + rand(...b.blink);
    // Staging: a random flourish waits until the mood has settled.
    if (b.keepAlive) nextFlourish = time + Math.max(1.5, rand(...b.keepAlive));
    if (changed || b.enter) play(b.enter ?? 'beat');
    if (hold && MOODS[name].hold) holdTimer = setTimeout(() => setMood(DEFAULT_MOOD), MOODS[name].hold);
  }

  function setLevel(v) { levelTarget = Math.max(0, Math.min(1, v)); }

  // Play a keep-alive now, e.g. a hop when something small goes right.
  function play(name) {
    if (!KEEP_ALIVES[name]) throw new Error(`Unknown keep-alive: ${name}`);
    finishSpin();
    lastFlourish = name;
    flourish = { def: KEEP_ALIVES[name], start: time };
    spun = 0;
  }

  // A spin ends on a whole turn, so cutting one short still lands the ring cleanly.
  function finishSpin() {
    if (flourish) phase += (samplePose(flourish.def, 1).spin ?? 0) - spun;
    spun = 0;
  }

  function onPointer(e) {
    const r = container.getBoundingClientRect();
    const unit = Math.min(r.width, r.height) / 2;
    pointer = { x: (e.clientX - r.left - r.width / 2) / unit, y: (e.clientY - r.top - r.height / 2) / unit };
    pointerAt = time;
  }
  addEventListener('pointermove', onPointer);

  // ---- where the eyes look ----
  function gaze(b) {
    const before = lookTarget;
    switch (b.look) {
      case 'wander':
        if (pointer && time - pointerAt < 3) {
          const len = Math.hypot(pointer.x, pointer.y) || 1;
          const k = Math.min(1, len) / len;
          lookTarget = { x: pointer.x * k * 0.8, y: pointer.y * k * 0.6 };
        } else if (time >= nextGlance) {
          lookTarget = Math.random() < 0.55 ? { x: 0, y: 0 } : { x: rand(-0.7, 0.7), y: rand(-0.5, 0.4) };
          nextGlance = time + rand(1.2, 4);
        }
        break;
      case 'ponder': // eyes drift up and to the side, circling lazily
        lookTarget = { x: 0.45 + 0.18 * Math.cos(time * 0.8), y: -0.55 + 0.12 * Math.sin(time * 1.1) };
        break;
      case 'aside': // looks toward the suggestion, glances back at the user
        if (time >= nextGlance) {
          const away = lookTarget.x < 0.3;
          lookTarget = away ? { x: 0.65, y: -0.1 } : { x: 0, y: 0 };
          nextGlance = time + (away ? rand(1.8, 3) : rand(0.5, 0.9));
        }
        break;
      case 'comet':
        lookTarget = { x: Math.cos(cometAngle) * 0.7, y: -Math.sin(cometAngle) * 0.5 };
        break;
      case 'down':
        lookTarget = { x: 0.1 * Math.sin(time * 0.6), y: 0.45 };
        break;
      default:
        lookTarget = { x: 0, y: 0 };
    }
    // Secondary action: a big change of gaze usually comes with a blink.
    if (b.blink && blinkStart < 0 && Math.hypot(lookTarget.x - before.x, lookTarget.y - before.y) > 0.6 &&
        Math.random() < 0.6) startBlink();
  }

  function startBlink() {
    blinkStart = time;
    doubleBlink = Math.random() < 0.2;
  }

  function blinkAmount(b) {
    if (b.blink && time >= blinkAt && blinkStart < 0) startBlink();
    if (blinkStart < 0) return 0;
    const t = (time - blinkStart) / 0.16;
    if (t >= 1) {
      if (doubleBlink) { doubleBlink = false; blinkStart = time + 0.08; }
      else { blinkStart = -1; if (b.blink) blinkAt = time + rand(...b.blink); }
      return 0;
    }
    return t < 0 ? 0 : Math.sin(Math.PI * t);
  }

  // ---- keep-alives: the current pose, and random flourishes for calm moods ----
  function currentPose(b) {
    if (!flourish && b.keepAlive && options.keepAlives !== false && time >= nextFlourish) {
      const pool = (b.keepAlives ?? []).filter(n => n !== lastFlourish);
      if (pool.length) play(pool[Math.floor(Math.random() * pool.length)]);
    }
    if (!flourish) return {};
    const p = (time - flourish.start) / flourish.def.dur;
    if (p >= 1) {
      finishSpin();
      flourish = null;
      if (b.keepAlive) nextFlourish = time + rand(...b.keepAlive);
      return {};
    }
    const pose = samplePose(flourish.def, p);
    if (pose.spin !== undefined) { phase += pose.spin - spun; spun = pose.spin; }
    return pose;
  }

  // ---- frame loop ----
  let raf = 0, last = 0;
  const autoplay = options.autoplay !== false;
  function frame(now) {
    raf = requestAnimationFrame(frame);
    const dt = Math.min(0.05, last ? (now - last) / 1000 : 0.016);
    last = now;
    update(dt);
  }

  function update(dt) {
    time += dt;

    const m = MOODS[mood];
    const b = m.behaviour;
    const tempo = b.tempo ?? 1;
    const step = (s, target, c) => spring(s, target, c.k * tempo, reduceMotion ? Math.max(1, c.z) : c.z, dt);

    for (const k of COLOUR_KEYS) {
      // Hue takes the short way round the colour wheel.
      const target = k === 'hue' ? springs.hue.x + wrapHalf(m.orb.hue - springs.hue.x) : m.orb[k];
      step(springs[k], target, SPRING.colour);
    }
    step(springs.scale, m.orb.scale, SPRING.size);
    for (const k of EYE_KEYS) step(springs[k], m.eyes[k] ?? 0, SPRING.eyes);
    step(springs.tilt, b.tilt ?? 0, SPRING.tilt);
    step(springs.sparkle, b.sparkle ?? 0, SPRING.colour);
    level = ease(level, levelTarget, dt, 14);

    const pose = currentPose(b);
    gaze(b);
    const lx = clamp(lookTarget.x + (pose.lookX ?? 0), -1, 1);
    const ly = clamp(lookTarget.y + (pose.lookY ?? 0), -1, 1);
    const lookRate = b.look === 'comet' ? 1.6 : 1; // keeps up with the comet
    spring(look.x, lx, SPRING.lookX.k * lookRate, SPRING.lookX.z, dt);
    spring(look.y, ly, SPRING.lookY.k * lookRate, SPRING.lookY.z, dt);

    // What gets drawn: the springs plus the keep-alive pose on top.
    const v = {};
    for (const k in springs) v[k] = springs[k].x;
    for (const [k, off] of Object.entries(pose)) if (k in v) v[k] += off;
    v.tilt += (pose.rot ?? 0) * motion;
    v.smile = clamp(v.smile, 0, 1);
    v.comet = clamp(v.comet, 0, 1);
    v.mOpen = clamp(v.mOpen, 0, 1);

    phase += v.speed * dt * motion;
    cometAngle = (cometAngle + dt * 3.2 * motion) % TAU;

    // Body: squash and stretch, offsets, breathing (secondary action).
    const breathe = (b.breathe ?? 0.01) * Math.sin(time * TAU * 0.25 * (b.breatheRate ?? 1));
    const talk = b.levelBody ? level * 0.05 : 0;
    const sq = ((pose.sq ?? 0) * POSE + breathe + talk) * motion;
    const stretch = { x: 1 / (1 + sq), y: 1 + sq }; // x * y = 1: area kept
    const R = BODY_RADIUS * v.scale;
    const shiver = b.shiver && !reduceMotion && Math.sin(time * 1.7) > 0.2 ? Math.sin(time * 38) * 0.006 : 0;
    const center = {
      x: ((pose.dx ?? 0) * POSE * motion) + shiver,
      y: ((pose.dy ?? 0) * POSE * motion) + (stretch.y - 1) * R, // squash about the base, not the middle
    };

    // Follow-through: the features are a looser part of the body, so they trail its moves.
    if (prevBody) {
      lag.x.x -= (center.x - prevBody.x) * 0.6;
      lag.y.x -= (center.y - prevBody.y) * 0.6;
    }
    prevBody = { ...center };
    spring(lag.x, 0, SPRING.lag.k, reduceMotion ? 1 : SPRING.lag.z, dt);
    spring(lag.y, 0, SPRING.lag.k, reduceMotion ? 1 : SPRING.lag.z, dt);

    draw(v, center, stretch, blinkAmount(b), b);
  }

  // ---- drawing ----
  const hsl = (h, s, l, a = 1) =>
    `hsla(${((h % 1) + 1) % 1 * 360}, ${clamp(s, 0, 1) * 100}%, ${clamp(l, 0, 1) * 100}%, ${a})`;

  // Line work only: one colour per mood for the outline, the ring and the features, over a very
  // faint wash of the same colour so the face has a little presence on any background.
  function draw(v, center, stretch, blink, b) {
    const W = canvas.width, H = canvas.height;
    ctx.clearRect(0, 0, W, H);
    const unit = Math.min(W, H) / 2;
    const R = BODY_RADIUS * v.scale * unit;
    const lightness = clamp(v.core * v.dim, 0.1, 0.9);
    const line = hsl(v.hue, v.sat, lightness);
    const stroke = Math.max(1.5, R * 0.05);
    const ringLevel = b.levelRing ? level * b.levelRing : 0;

    ctx.save();
    ctx.translate(W / 2 + center.x * unit, H / 2 - center.y * unit);
    ctx.scale(stretch.x, stretch.y);
    ctx.lineCap = ctx.lineJoin = 'round';
    ctx.strokeStyle = ctx.fillStyle = line;

    drawRing(v, R, ringLevel, line, stroke);

    // The outline: a closed line with a softly wobbling edge.
    const edge = (a) => R * (1 + v.wobble * 0.03 *
      (Math.sin(a * 3 + time * 1.3) + 0.6 * Math.sin(a * 5 - time * 0.9) + 0.4 * Math.sin(a * 2 + time * 0.5)));
    ctx.beginPath();
    for (let i = 0; i <= 96; i++) {
      const a = (i / 96) * TAU, r = edge(a);
      i ? ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r) : ctx.moveTo(Math.cos(a) * r, Math.sin(a) * r);
    }
    ctx.closePath();
    ctx.globalAlpha = 0.07;
    ctx.fill();
    ctx.globalAlpha = 1;
    ctx.lineWidth = stroke;
    ctx.stroke();

    // Features sit in a looser frame: they trail the body and tilt with the head.
    ctx.save();
    ctx.translate(lag.x.x * unit, -lag.y.x * unit);
    ctx.rotate(v.tilt);
    const RF = R * FEATURE;
    const talk = b.levelEyes ? 1 - level * 0.3 : 1;
    const lift = b.levelEyes ? level * 0.03 : 0;
    for (const side of [-1, 1]) {
      const size = side < 0 ? v.sizeL : v.sizeR;
      const w = v.w * RF * size;
      const h = Math.max(v.h * RF * size * talk * (1 - 0.92 * blink), 0);
      const x = side * v.gap * RF + look.x.x * 0.2 * RF;
      const y = -(v.y + lift) * RF + look.y.x * 0.16 * RF;
      drawEye(x, y, w, h, side < 0 ? v.tiltL : v.tiltR, v.smile, stroke);
    }
    drawMouth(v, RF, b, stroke);
    ctx.restore();   // features
    ctx.restore();   // body frame

    if (b.zzz) drawZzz(W / 2 + center.x * unit + R * 0.62, H / 2 - center.y * unit - R * 0.8, R, line);
  }

  // The ring: a few short arcs circling the outline, turned by the phase. Brighter as `ring`
  // grows and as the voice rises. While syncing, one arc races round with a fading tail.
  function drawRing(v, R, ringLevel, line, stroke) {
    const orbit = R * (1.14 + ringLevel * 0.05);
    ctx.lineWidth = Math.max(1, stroke * 0.55);
    if (v.ring > 0.02) {
      for (let i = 0; i < 3; i++) {
        const a = phase * TAU + (i / 3) * TAU;
        ctx.globalAlpha = clamp(v.ring * (0.35 + 0.15 * Math.sin(time * 1.2 + i * 2)) , 0, 1);
        ctx.beginPath();
        ctx.arc(0, 0, orbit, a, a + 0.5 + ringLevel * 0.5);
        ctx.stroke();
      }
    }
    if (v.comet > 0.02) {
      for (let i = 0; i < 6; i++) {
        const a = cometAngle - i * 0.16;
        ctx.globalAlpha = v.comet * (1 - i / 6);
        ctx.beginPath();
        ctx.arc(0, 0, orbit, a - 0.16, a);
        ctx.stroke();
      }
    }
    ctx.globalAlpha = 1;
  }

  // An eye is a short vertical line. As it closes (a blink, sleep) it turns into a flat line, and a
  // smile bends it into a small ^.
  function drawEye(x, y, w, h, tilt, smile, stroke) {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(tilt);
    const lw = Math.max(stroke * 1.1, w * 0.9);
    ctx.lineWidth = lw;
    const arcShare = smoothstep(0.4, 0.65, smile);
    const closed = 1 - smoothstep(0.3, 0.9, h / Math.max(w, 1));
    if (arcShare < 0.99) {
      ctx.globalAlpha = 1 - arcShare;
      const half = Math.max(0, h / 2 - lw / 2), hx = closed * lw * 1.1;
      ctx.beginPath();
      ctx.moveTo(-hx, -half);
      ctx.lineTo(hx, half);
      ctx.stroke();
    }
    if (arcShare > 0.01) {
      ctx.globalAlpha = arcShare;
      const radius = lw * 1.15, span = 1.05;
      ctx.beginPath();
      ctx.arc(0, radius * 0.6, radius, -Math.PI / 2 - span, -Math.PI / 2 + span);
      ctx.stroke();
    }
    ctx.restore();
  }

  // The mouth: one line, curved a little for a smile or a frown. Speaking opens it into a small
  // outline that follows the voice.
  function drawMouth(v, RF, b, stroke) {
    const open = clamp(v.mOpen + (b.levelEyes ? level * 0.5 : 0), 0, 1) * 0.6;
    const w = Math.max(RF * 0.05, v.mW * RF * MOUTH);
    const c = clamp(v.mCurve, -1, 1) * 0.55;
    ctx.save();
    ctx.translate(look.x.x * 0.1 * RF, -v.mY * RF);
    ctx.lineWidth = stroke;
    ctx.beginPath();
    ctx.moveTo(-w / 2, -c * w * 0.08);
    ctx.quadraticCurveTo(0, c * w * 0.5, w / 2, -c * w * 0.08);
    if (open > 0.05) ctx.quadraticCurveTo(0, c * w * 0.5 + open * w * 1.5, -w / 2, -c * w * 0.08);
    ctx.stroke();
    ctx.restore();
  }

  function drawZzz(x, y, R, colour) {
    ctx.save();
    ctx.fillStyle = colour;
    ctx.textAlign = 'center';
    for (let i = 0; i < 3; i++) {
      const t = (time * 0.35 + i / 3) % 1;
      ctx.globalAlpha = Math.sin(Math.PI * t) * 0.7;
      ctx.font = `500 ${Math.round(R * (0.14 + t * 0.12))}px system-ui, sans-serif`;
      ctx.fillText('z', x + t * R * 0.3 + Math.sin(t * 6) * R * 0.04, y - t * R * 0.6);
    }
    ctx.restore();
  }

  // ---- sizing and lifecycle ----
  function resize() {
    const r = container.getBoundingClientRect();
    const dpr = Math.min(devicePixelRatio || 1, 2);
    canvas.width = Math.max(1, Math.round(r.width * dpr));
    canvas.height = Math.max(1, Math.round(r.height * dpr));
    if (!autoplay && ready) update(0); // resizing clears the canvas; repaint the held frame
  }
  let ready = false;
  const ro = new ResizeObserver(resize);
  ro.observe(container);
  resize();

  function onVisibility() {
    cancelAnimationFrame(raf);
    last = 0;
    if (!document.hidden && autoplay) raf = requestAnimationFrame(frame);
  }
  document.addEventListener('visibilitychange', onVisibility);
  setMood(mood);
  ready = true;
  if (autoplay) raf = requestAnimationFrame(frame);

  // With autoplay: false, the caller drives the clock (tests, pose sheets).
  function stepBy(seconds) {
    for (let t = 0; t < seconds - 1e-9; t += 1 / 60) update(Math.min(1 / 60, seconds - t));
  }

  return {
    setMood,
    setLevel,
    play,
    step: stepBy,
    get mood() { return mood; },
    destroy() {
      cancelAnimationFrame(raf);
      clearTimeout(holdTimer);
      ro.disconnect();
      removeEventListener('pointermove', onPointer);
      document.removeEventListener('visibilitychange', onVisibility);
      canvas.remove();
    },
  };
}

// A keep-alive's pose at p (0..1): a Catmull-Rom curve through its keyed poses, so
// the motion passes through every pose without stopping dead at each one.
function samplePose(def, p) {
  const keys = def.keys;
  let i = 0;
  while (i < keys.length - 2 && p > keys[i + 1][0]) i++;
  const [t1, P1] = keys[i];
  const [t2, P2] = keys[i + 1];
  const P0 = (keys[i - 1] ?? keys[i])[1];
  const P3 = (keys[i + 2] ?? keys[i + 1])[1];
  const u = clamp((p - t1) / (t2 - t1), 0, 1);
  const out = {};
  for (const f of new Set([...Object.keys(P0), ...Object.keys(P1), ...Object.keys(P2), ...Object.keys(P3)])) {
    const a = P0[f] ?? 0, b = P1[f] ?? 0, c = P2[f] ?? 0, d = P3[f] ?? 0;
    out[f] = 0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);
  }
  return out;
}

function layer(container) {
  const c = document.createElement('canvas');
  c.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;display:block;';
  container.appendChild(c);
  return c;
}

// Damped spring, stepped in small slices so stiff springs stay stable.
function spring(s, target, k, z, dt) {
  const n = Math.ceil(dt / 0.008);
  const h = dt / n;
  const c = 2 * z * Math.sqrt(k);
  for (let i = 0; i < n; i++) {
    s.v += (-k * (s.x - target) - c * s.v) * h;
    s.x += s.v * h;
  }
}

function ease(from, to, dt, rate) { return from + (to - from) * (1 - Math.exp(-dt * rate)); }
function rand(a, b) { return a + Math.random() * (b - a); }
function clamp(x, a, b) { return Math.min(b, Math.max(a, x)); }
function wrapHalf(d) { return ((d % 1) + 1.5) % 1 - 0.5; }
function smoothstep(a, b, x) { const t = clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
