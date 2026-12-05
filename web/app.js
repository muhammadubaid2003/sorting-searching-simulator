"use strict";
// This file only displays results. C# generates the list and does all the
// sorting, searching, counting and timing.

const $ = id => document.getElementById(id);
const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");

const state = {
  original: [],      // the unsorted list, never changed
  run: 0,            // changes on Start over, so old replies and animations are ignored
  locked: false,     // true from Start search until Start over
  target: 0,
  linear: null,
  sort: null,
  binary: null,
  player: null       // the animation that is playing now
};

// What the canvas is showing.
let view = { mode: "idle", list: [] };

// ---------- Helpers ----------

async function api(path, body) {
  let response;
  try {
    response = await fetch("/api/" + path, body === undefined ? {} : {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
  } catch {
    throw new Error("Cannot reach the C# server. Start it again with run.bat.");
  }
  const data = await response.json();
  if (!response.ok) throw new Error(data.error);
  return data;
}

function el(tag, options = {}, ...children) {
  const node = document.createElement(tag);
  Object.assign(node, options);
  node.append(...children);
  return node;
}

function svg(tag, attributes, text) {
  const node = document.createElementNS("http://www.w3.org/2000/svg", tag);
  for (const [name, value] of Object.entries(attributes)) node.setAttribute(name, value);
  if (text !== undefined) node.textContent = text;
  return node;
}

const whole = value => Math.round(value).toLocaleString("en-US");
const decimal = value => value.toLocaleString("en-US", { maximumFractionDigits: value < 100 ? 2 : 0 });

function time(ns) {
  if (ns < 1000) return ns.toFixed(1) + " ns";
  if (ns < 1e6) return (ns / 1000).toFixed(2) + " µs";
  if (ns < 1e9) return (ns / 1e6).toFixed(2) + " ms";
  return (ns / 1e9).toFixed(2) + " s";
}

function showError(message) { $("error").textContent = message; }

function setStage(stage) {
  for (const item of $("stages").children) {
    const number = Number(item.dataset.stage);
    item.className = number < stage ? "done" : number === stage ? "active" : "";
    if (number === stage) item.setAttribute("aria-current", "step");
    else item.removeAttribute("aria-current");
  }
}

function setLegend(items) {
  $("legend").replaceChildren(...items.map(([color, label]) => {
    const swatch = el("span", { className: "swatch" });
    swatch.style.background = `var(${color})`;
    return el("li", {}, swatch, label);
  }));
}

function reveal(node, block) {
  node.scrollIntoView({ behavior: reducedMotion.matches ? "auto" : "smooth", block });
}

// ---------- Canvas ----------

const canvas = $("canvas");
const context = canvas.getContext("2d");
let layout = { columns: 1, cellWidth: 1, cellHeight: 1, top: 0 };

// Large lists get smaller cells. Numbers are hidden when they no longer fit.
function resizeCanvas() {
  const width = canvas.parentElement.clientWidth;
  const count = Math.max(1, view.list.length);
  const maxHeight = 440;
  let cell = Math.sqrt(width * maxHeight / count * 1.4);
  if (cell < 32) cell = Math.sqrt(width * maxHeight / count);
  cell = Math.max(3, Math.min(64, cell));
  const columns = Math.max(1, Math.min(count, Math.floor(width / cell)));
  const rows = Math.ceil(count / columns);
  const cellWidth = Math.min(72, width / columns);
  const cellHeight = Math.min(40, maxHeight / rows);
  const top = 40;   // space for the moving label above the first row
  const height = top + rows * cellHeight + 4;

  layout = { columns, cellWidth, cellHeight, top, width, height };
  const scale = devicePixelRatio || 1;
  canvas.width = Math.round(width * scale);
  canvas.height = Math.round(height * scale);
  canvas.style.height = height + "px";
  context.setTransform(scale, 0, 0, scale, 0, 0);
  draw();
}

function cellPosition(index) {
  return {
    x: (index % layout.columns) * layout.cellWidth,
    y: layout.top + Math.floor(index / layout.columns) * layout.cellHeight
  };
}

function draw() {
  const css = getComputedStyle(document.documentElement);
  const color = name => css.getPropertyValue(name).trim();
  const colors = {
    cell: color("--cell"), seen: color("--cell-seen"), dim: color("--cell-dim"),
    ink: color("--cell-ink"), inkDim: color("--cell-ink-dim"),
    current: color("--current"), found: color("--found"),
    surface: color("--surface"), line: color("--ink")
  };
  const { cellWidth, cellHeight } = layout;
  const gap = cellWidth > 14 ? 2 : cellWidth > 6 ? 1 : 0.5;
  const showNumbers = cellWidth >= 32 && cellHeight >= 14;

  context.clearRect(0, 0, layout.width, layout.height);
  context.textAlign = "center";
  context.textBaseline = "middle";
  context.font = `${Math.min(15, Math.floor(cellWidth / 2.9))}px "Cascadia Mono", Consolas, monospace`;

  if (view.mode === "moving") {
    // Each number slides from its unsorted position to its sorted position.
    const t = view.progress;
    const eased = t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
    view.list.forEach((value, to) => {
      const start = cellPosition(view.from[to]);
      const end = cellPosition(to);
      drawCell(start.x + (end.x - start.x) * eased, start.y + (end.y - start.y) * eased,
        value, colors.seen, colors.ink);
    });
    return;
  }

  const step = view.mode === "search" ? view.steps[view.index] : null;
  view.list.forEach((value, index) => {
    let fill = colors.cell;
    let ink = colors.ink;
    if (step && view.binary) {
      const inRange = index >= step[0] && index <= step[2];
      fill = inRange ? colors.seen : colors.dim;
      if (!inRange) ink = colors.inkDim;
    } else if (step && index <= step[1]) {
      fill = colors.seen;
    }
    const { x, y } = cellPosition(index);
    drawCell(x, y, value, fill, ink);
  });
  if (step) drawMarker(step[1]);

  function drawCell(x, y, value, fill, ink) {
    context.fillStyle = fill;
    context.fillRect(x, y, cellWidth - gap, cellHeight - gap);
    if (showNumbers) {
      context.fillStyle = ink;
      context.fillText(value, x + (cellWidth - gap) / 2, y + (cellHeight - gap) / 2);
    }
  }

  // The box and label that move to the number being checked.
  function drawMarker(index) {
    const value = view.list[index];
    const match = value === view.target;
    const fill = match ? colors.found : colors.current;
    const now = cellPosition(index);
    let { x, y } = now;
    if (view.index > 0 && view.glide < 1) {
      const before = cellPosition(view.steps[view.index - 1][1]);
      const sameRow = before.y === now.y;
      if (view.binary || sameRow) {   // do not slide backwards across a row change
        const eased = 1 - Math.pow(1 - view.glide, 3);
        x = before.x + (now.x - before.x) * eased;
        y = before.y + (now.y - before.y) * eased;
      }
    }

    const centerX = x + (cellWidth - gap) / 2;
    const centerY = y + (cellHeight - gap) / 2;
    const boxWidth = Math.max(14, cellWidth + 4);
    const boxHeight = Math.max(14, cellHeight + 4);
    context.fillStyle = fill;
    context.strokeStyle = colors.surface;
    context.lineWidth = 2;
    context.beginPath();
    context.roundRect(centerX - boxWidth / 2, centerY - boxHeight / 2, boxWidth, boxHeight, 4);
    context.fill();
    context.stroke();
    if (showNumbers) {
      context.fillStyle = "#0b0b0b";
      context.fillText(value, centerX, centerY);
    }

    const text = `${value} ${match ? "=" : "≠"} ${view.target}`;
    context.font = `600 15px "Cascadia Mono", Consolas, monospace`;
    const width = context.measureText(text).width + 18;
    const left = Math.max(1, Math.min(layout.width - width - 1, centerX - width / 2));
    const top = centerY - boxHeight / 2 - 31;
    context.fillStyle = colors.surface;
    context.strokeStyle = colors.line;
    context.lineWidth = 1.5;
    context.beginPath();
    context.roundRect(left, top, width, 26, 5);
    context.fill();
    context.stroke();
    context.fillStyle = colors.line;
    context.fillText(text, left + width / 2, top + 13);
  }
}

function cellAt(event) {
  const box = canvas.getBoundingClientRect();
  const column = Math.floor((event.clientX - box.left) / layout.cellWidth);
  const row = Math.floor((event.clientY - box.top - layout.top) / layout.cellHeight);
  const index = row * layout.columns + column;
  const valid = row >= 0 && column >= 0 && column < layout.columns && index < view.list.length;
  return valid && view.mode !== "moving" ? index : -1;
}

canvas.addEventListener("pointermove", event => {
  const index = cellAt(event);
  const tip = $("cellTip");
  tip.hidden = index < 0;
  if (index < 0) return;
  tip.replaceChildren(el("strong", { textContent: view.list[index] }), ` at position ${index + 1}`);
  const { x, y } = cellPosition(index);
  tip.style.left = Math.max(0, Math.min(layout.width - tip.offsetWidth, x)) + "px";
  tip.style.top = y + layout.cellHeight + 4 + "px";
});
canvas.addEventListener("pointerleave", () => { $("cellTip").hidden = true; });
canvas.addEventListener("click", event => {
  const index = cellAt(event);
  if (!state.locked && index >= 0) $("target").value = view.list[index];
});

// ---------- Animation ----------

// Calls onFrame(elapsed ms) until the duration ends or the user presses Skip.
// Resolves to false if the user pressed Start over.
function play(duration, onFrame) {
  return new Promise(resolve => {
    const player = { paused: false, finish };
    let elapsed = 0;
    let last = performance.now();
    let frame = requestAnimationFrame(tick);
    state.player = player;
    $("pause").textContent = "Pause";
    $("player").hidden = false;

    function tick(now) {
      if (!player.paused) elapsed += (now - last) * Number($("speed").value);
      last = now;
      if (elapsed >= duration) return finish(true);
      onFrame(Math.max(0, elapsed));
      frame = requestAnimationFrame(tick);
    }
    function finish(completed) {
      cancelAnimationFrame(frame);
      state.player = null;
      $("player").hidden = true;
      if (completed) onFrame(duration);
      resolve(completed);
    }
  });
}

async function animateSearch(list, result, binary) {
  const steps = result.steps;
  // Binary search is slow enough to follow. Long linear searches speed up to take
  // about 12 seconds at 1x, and may pass several numbers per frame.
  const delay = binary ? 1400 : Math.min(450, 12000 / steps.length);
  view = { mode: "search", list, steps, binary, target: state.target, index: 0, glide: 1 };
  resizeCanvas();

  // Hold the last frame so the result can be seen before the page scrolls.
  const hold = 1000;
  return play(delay * steps.length + hold, elapsed => {
    const position = elapsed / delay;
    view.index = Math.min(steps.length - 1, Math.floor(position));
    const canGlide = !reducedMotion.matches && delay >= 100;
    view.glide = canGlide ? Math.min(1, (position - view.index) * 2.5) : 1;
    $("step").textContent = describeStep(list, steps, view.index, binary);
    draw();
  });
}

function describeStep(list, steps, index, binary) {
  const [low, checked, high] = steps[index];
  const value = list[checked];
  const start = `Check ${whole(index + 1)}: `;
  if (!binary) {
    return `${start}position ${whole(checked + 1)} is ${value}. ` +
      (value === state.target ? "Found!" : checked === list.length - 1 ? "End of list." : "Not a match, move right.");
  }
  const range = `low ${whole(low + 1)}, middle ${whole(checked + 1)}, high ${whole(high + 1)}. `;
  if (value === state.target) return `${start}${range}${value} = ${state.target}. Found!`;
  const last = index === steps.length - 1;
  const sign = value < state.target ? "<" : ">";
  const action = last ? "No numbers left." : value < state.target ? "Keep the right half." : "Keep the left half.";
  return `${start}${range}${value} ${sign} ${state.target}. ${action}`;
}

function foundMessage(result) {
  const checks = `${whole(result.steps.length)} ${result.steps.length === 1 ? "check" : "checks"}`;
  return result.foundIndex < 0
    ? `${state.target} is not in the list. It took ${checks} to be sure.`
    : `Found ${state.target} at position ${whole(result.foundIndex + 1)} after ${checks}.`;
}

// ---------- Stages ----------

// Runs one stage. If it fails, "retry" makes it possible to try again.
async function runStage(work, retry) {
  const run = state.run;
  showError("");
  try {
    await work(() => run === state.run);
  } catch (error) {
    if (run !== state.run) return;
    showError(error.message);
    $("status").textContent = "This step could not be completed.";
    reveal($("setup"), "nearest");
    retry();
  }
}

function beginStage(stage, title, status) {
  setStage(stage);
  $("simTitle").textContent = title;
  $("status").textContent = status;
  $("step").textContent = "";
  reveal($("simulation"), "start");
}

function stageOne() {
  return runStage(async current => {
    beginStage(1, "Linear search on the unsorted list", "Running the search in C#…");
    const result = await api("linear-search", { list: state.original, target: state.target });
    if (!current()) return;
    state.linear = result;
    $("status").textContent = `Looking for ${state.target}, one number at a time.`;
    setLegend([["--cell", "Not checked"], ["--cell-seen", "Checked"], ["--current", "Checking now"], ["--found", "Found"]]);
    if (!await animateSearch(state.original, result, false)) return;
    $("status").textContent = foundMessage(result);
    addSearchAnalysis("Search on the unsorted list", result, "Next: sort the list", stageTwo);
  }, reset);
}

function stageTwo(button) {
  return runStage(async current => {
    beginStage(2, "Sorting the list", "Sorting, counting and timing in C#…");
    const result = await api("sort", { list: state.original, algorithm: $("algorithm").value });
    if (!current()) return;
    state.sort = result;

    const oldPosition = new Map(state.original.map((value, index) => [value, index]));
    const from = result.sorted.map(value => oldPosition.get(value));
    view = { mode: "moving", list: result.sorted, from, progress: 0 };
    $("status").textContent = `${result.complexity.name} is done. Each number is moving to its sorted position.`;
    $("step").textContent = "This shows before and after, not each step of the algorithm.";
    setLegend([]);
    resizeCanvas();
    const duration = reducedMotion.matches ? 1 : 2200;
    if (!await play(duration, elapsed => { view.progress = elapsed / duration; draw(); })) return;

    view = { mode: "idle", list: result.sorted };
    draw();
    $("status").textContent = `The list is sorted. ${result.complexity.name} used ${whole(result.comparisons + result.moves)} operations.`;
    $("step").textContent = "";
    addSortAnalysis(result);
  }, () => { button.disabled = false; });
}

function stageThree(button) {
  return runStage(async current => {
    beginStage(3, "Binary search on the sorted list", "Running the search in C#…");
    const result = await api("binary-search", {
      list: state.sort.sorted,
      target: state.target,
      sortOperations: state.sort.comparisons + state.sort.moves
    });
    if (!current()) return;
    state.binary = result;
    $("status").textContent = `Looking for ${state.target} by halving the list each time.`;
    setLegend([["--cell-seen", "Still possible"], ["--cell-dim", "Ruled out"], ["--current", "Middle, checking now"], ["--found", "Found"]]);
    if (!await animateSearch(state.sort.sorted, result, true)) return;
    setStage(4);
    $("status").textContent = foundMessage(result);
    const card = addSearchAnalysis("Search on the sorted list", result);
    addSummary();
    reveal(card, "start");
  }, () => { button.disabled = false; });
}

// ---------- Analysis panels ----------

function addSearchAnalysis(title, result, nextLabel, next) {
  return addAnalysis(title, result, [
    ["Result", result.foundIndex < 0 ? "Not found" : `Position ${whole(result.foundIndex + 1)}`],
    ["Numbers checked", `${whole(result.steps.length)} of ${whole(state.original.length)}`],
    ["This search was", result.caseName],
    ["Time (median)", time(result.timeNs)]
  ], nextLabel, next);
}

function addSortAnalysis(result) {
  return addAnalysis(`Sorting with ${result.complexity.name}`, result, [
    ["Comparisons", whole(result.comparisons)],
    ["Moves (array writes)", whole(result.moves)],
    ["Total operations", whole(result.comparisons + result.moves)],
    ["Time (median)", time(result.timeNs)]
  ], "Next: search the sorted list", stageThree);
}

function addAnalysis(title, result, facts, nextLabel, next) {
  const { complexity, growth } = result;
  const rows = [
    ["Best case", complexity.best],
    ["Average case", complexity.average],
    ["Worst case", complexity.worst],
    ["Extra space", complexity.space]
  ];
  if (complexity.stable) rows.push(["Stable", complexity.stable]);

  const card = el("section", { className: "panel" },
    el("h2", { textContent: title }),
    el("dl", { className: "facts" }, ...facts.map(([name, value]) =>
      el("div", {}, el("dt", { textContent: name }), el("dd", { textContent: value })))),
    el("div", { className: "columns" },
      el("div", {},
        el("h3", { textContent: `Time complexity: ${complexity.name}` }),
        table(null, rows),
        el("p", { className: "note", textContent: complexity.note })),
      el("div", {},
        el("h3", { textContent: `Growth rate: ${growth.name}, ${growth.formula}` }),
        el("p", {
          className: "muted",
          textContent: `From n = ${whole(growth.fromN)} to ${whole(growth.toN)}, measured ${growth.unit} grew ` +
            `${growth.measuredRatio.toFixed(2)}×. The comparison curve grew ${growth.referenceRatio.toFixed(2)}×.`
        }),
        chart(growth))));

  if (next) {
    const button = el("button", { type: "button", className: "primary next", textContent: nextLabel });
    button.addEventListener("click", () => {
      button.disabled = true;
      next(button).then(() => { if (button.disabled) button.hidden = true; });
    });
    card.append(button);
  }
  $("results").append(card);
  reveal(card, "nearest");
  return card;
}

function addSummary() {
  const { linear, sort, binary } = state;
  const sortOperations = sort.comparisons + sort.moves;
  const n = whole(state.original.length);
  const verdict = binary.breakEven === 0
    ? "For this list, sorting first does not reduce the average search work."
    : `Sorting first is estimated to pay off after about ${whole(binary.breakEven)} ` +
      `${binary.breakEven === 1 ? "search" : "searches"} of this list.`;

  $("results").append(el("section", { className: "panel" },
    el("h2", { textContent: "Is it worth sorting first?" }),
    el("p", { className: "verdict", textContent: verdict }),
    table(["Stage", "Average growth", "Work done", "Time"], [
      ["Linear search, unsorted list", linear.complexity.average, `${whole(linear.steps.length)} checks`, time(linear.timeNs)],
      [sort.complexity.name, sort.complexity.average, `${whole(sortOperations)} operations`, time(sort.timeNs)],
      ["Binary search, sorted list", binary.complexity.average, `${whole(binary.steps.length)} checks`, time(binary.timeNs)],
      ["Sort + binary search", sort.complexity.average, `${whole(sortOperations + binary.steps.length)} operations`,
        time(sort.timeNs + binary.timeNs)]
    ], true),
    el("p", {
      className: "note",
      textContent: `The estimate uses average checks when the number is in the list (n = ${n}). It counts each ` +
        "check, comparison and move as one operation. Times exclude the animation, " +
        "depend on this computer and may vary between runs."
    })));
}

function table(headings, rows, totalLast = false) {
  const numeric = column => headings !== null && column > 0 ? "num" : "";
  const node = el("table");
  if (headings) {
    node.append(el("thead", {}, el("tr", {}, ...headings.map((text, column) =>
      el("th", { scope: "col", textContent: text, className: numeric(column) })))));
  }
  node.append(el("tbody", {}, ...rows.map((row, index) =>
    el("tr", { className: totalLast && index === rows.length - 1 ? "total" : "" },
      ...row.map((text, column) => column === 0
        ? el("th", { scope: "row", textContent: text })
        : el("td", { textContent: text, className: numeric(column) }))))));
  return el("div", { className: "tableWrap" }, node);
}

// ---------- Growth graph ----------

function niceStep(max) {
  const rough = max / 4;
  const power = Math.pow(10, Math.floor(Math.log10(rough)));
  return [1, 2, 5, 10].map(value => value * power).find(value => value >= rough);
}

function chart(growth) {
  const narrow = innerWidth < 760;   // keep labels readable on phones
  const width = narrow ? 360 : 600, height = narrow ? 250 : 290;
  const left = 58, right = 16, top = 28, bottom = 44;
  const points = growth.points;
  const maxN = points[points.length - 1].n;
  const maxValue = Math.max(...points.map(point => Math.max(point.measured, point.reference)));
  const step = niceStep(maxValue);
  const maxY = Math.ceil(maxValue / step) * step;
  const x = n => left + n / maxN * (width - left - right);
  const y = value => height - bottom - value / maxY * (height - top - bottom);
  const tick = value => maxY >= 10000
    ? value.toLocaleString("en-US", { notation: "compact" }) : decimal(value);
  const series = [
    { key: "reference", label: growth.referenceLabel, color: "var(--series-2)" },
    { key: "measured", label: growth.measuredLabel, color: "var(--series-1)" }
  ];

  const root = svg("svg", {
    viewBox: `0 0 ${width} ${height}`, role: "img", tabindex: "0",
    "aria-label": `Line graph of ${growth.unit} as n grows to ${whole(maxN)}. ` +
      "Use the left and right arrow keys to read the values. They are also in the table below."
  });
  for (let value = 0; value <= maxY + step / 2; value += step) {
    root.append(
      svg("line", { class: "grid", x1: left, x2: width - right, y1: y(value), y2: y(value) }),
      svg("text", { x: left - 8, y: y(value) + 4, "text-anchor": "end" }, tick(value)));
  }
  for (const point of points) {
    if (narrow && points.indexOf(point) % 2 === 0) continue;
    root.append(svg("text", { x: x(point.n), y: height - bottom + 18, "text-anchor": "middle" }, whole(point.n)));
  }
  root.append(
    svg("text", { x: left - 8, y: 12, "text-anchor": "start" }, growth.unit),
    svg("text", { x: (left + width - right) / 2, y: height - 6, "text-anchor": "middle" }, "List size (n)"));

  const cross = svg("line", { class: "cross", y1: top, y2: height - bottom, visibility: "hidden" });
  root.append(cross);
  for (const { key, color } of series) {
    const line = svg("polyline", {
      points: points.map(point => `${x(point.n)},${y(point[key])}`).join(" "),
      fill: "none", "stroke-width": 2, "stroke-linejoin": "round", "stroke-linecap": "round"
    });
    line.style.stroke = color;
    root.append(line);
  }
  for (const point of points) {   // dots show which values were measured
    const dot = svg("circle", { cx: x(point.n), cy: y(point.measured), r: 4, "stroke-width": 2 });
    dot.style.fill = "var(--series-1)";
    dot.style.stroke = "var(--surface)";
    root.append(dot);
  }

  const tip = el("div", { className: "tooltip", hidden: true });
  const wrap = el("div", { className: "chart" }, root, tip);
  let selected = points.length - 1;

  function show(index) {
    selected = index;
    const point = points[index];
    cross.setAttribute("x1", x(point.n));
    cross.setAttribute("x2", x(point.n));
    cross.setAttribute("visibility", "visible");
    tip.replaceChildren(`n = ${whole(point.n)}`, ...[...series].reverse().map(({ key, label, color }) => {
      const swatch = el("span", { className: "swatch line" });
      swatch.style.background = color;
      return el("div", {}, swatch, el("strong", { textContent: decimal(point[key]) }),
        key === "measured" ? "measured" : "comparison curve");
    }));
    tip.hidden = false;
    const at = x(point.n) / width * wrap.clientWidth;
    const offset = at > wrap.clientWidth / 2 ? -tip.offsetWidth - 12 : 12;
    tip.style.left = Math.max(0, Math.min(wrap.clientWidth - tip.offsetWidth, at + offset)) + "px";
    tip.style.top = "24px";
  }
  function hide() {
    tip.hidden = true;
    cross.setAttribute("visibility", "hidden");
  }

  root.addEventListener("pointermove", event => {
    const box = root.getBoundingClientRect();
    const position = (event.clientX - box.left) / box.width * width;
    let nearest = 0;
    points.forEach((point, index) => {
      if (Math.abs(x(point.n) - position) < Math.abs(x(points[nearest].n) - position)) nearest = index;
    });
    show(nearest);
  });
  root.addEventListener("pointerleave", hide);
  root.addEventListener("focus", () => show(selected));
  root.addEventListener("blur", hide);
  root.addEventListener("keydown", event => {
    const change = { ArrowLeft: -1, ArrowRight: 1 }[event.key];
    if (!change) return;
    event.preventDefault();
    show(Math.max(0, Math.min(points.length - 1, selected + change)));
  });

  const legend = el("ul", { className: "legend" }, ...[...series].reverse().map(({ label, color }) => {
    const swatch = el("span", { className: "swatch line" });
    swatch.style.background = color;
    return el("li", {}, swatch, label);
  }));
  const values = el("details", {},
    el("summary", { textContent: "Show graph values" }),
    table(["n", "Measured", "Comparison curve"],
      points.map(point => [whole(point.n), decimal(point.measured), decimal(point.reference)])));
  return el("div", {}, wrap, legend, values);
}

// ---------- Setup ----------

function setLocked(locked) {
  state.locked = locked;
  for (const id of ["size", "customSize", "algorithm", "generate", "target", "pick", "start"]) {
    $(id).disabled = locked;
  }
  $("reset").hidden = !locked;
  canvas.classList.toggle("pickable", !locked);
}

// Returns to the same unsorted list, ready for another search or algorithm.
function reset() {
  state.run++;
  if (state.player) state.player.finish(false);
  state.linear = state.sort = state.binary = null;
  $("results").replaceChildren();
  $("step").textContent = "";
  setLocked(false);
  setStage(0);
  setLegend([]);
  $("simTitle").textContent = "Unsorted list";
  $("status").textContent = `${whole(state.original.length)} unique numbers. Type a number to search for, or click one in the list.`;
  view = { mode: "idle", list: state.original };
  resizeCanvas();
}

async function generate() {
  const input = $("size").value === "custom" ? $("customSize") : $("size");
  const size = Number(input.value);
  if (!Number.isInteger(size) || size < 10 || size > 10000) {
    showError("Enter a whole number from 10 to 10000 for the list size.");
    input.focus();
    return;
  }
  showError("");
  $("generate").disabled = $("start").disabled = true;
  try {
    state.original = await api("generate", { size });
    $("target").value = "";
    reset();
  } catch (error) {
    showError(error.message);
  } finally {
    $("generate").disabled = $("start").disabled = false;
  }
}

$("size").addEventListener("change", () => {
  const custom = $("size").value === "custom";
  $("customSize").hidden = !custom;
  if (custom) $("customSize").focus();
  else generate();
});
$("customSize").addEventListener("keydown", event => {
  if (event.key !== "Enter") return;
  event.preventDefault();
  generate();
});
$("generate").addEventListener("click", generate);
$("pick").addEventListener("click", () => {
  if (state.original.length === 0) return showError("Generate a list first.");
  $("target").value = state.original[Math.floor(Math.random() * state.original.length)];
});
$("reset").addEventListener("click", () => { showError(""); reset(); });

$("setup").addEventListener("submit", event => {
  event.preventDefault();
  if (state.locked) return;
  const target = Number($("target").value);
  if (state.original.length === 0) return showError("Generate a list first.");
  if ($("target").value === "" || !Number.isInteger(target) || Math.abs(target) > 2147483647) {
    showError("Enter a whole number to search for.");
    $("target").focus();
    return;
  }
  state.target = target;
  setLocked(true);
  stageOne();
});

$("pause").addEventListener("click", () => {
  if (!state.player) return;
  state.player.paused = !state.player.paused;
  $("pause").textContent = state.player.paused ? "Resume" : "Pause";
});
$("skip").addEventListener("click", () => { if (state.player) state.player.finish(true); });

new ResizeObserver(() => {
  if (canvas.parentElement.clientWidth !== layout.width) resizeCanvas();
}).observe(canvas.parentElement);
matchMedia("(prefers-color-scheme: dark)").addEventListener("change", draw);

(async () => {
  try {
    const algorithms = await api("algorithms");
    $("algorithm").replaceChildren(...algorithms.map(item =>
      el("option", { value: item.key, textContent: `${item.name}, ${item.average}` })));
    $("algorithm").value = "Merge";
    await generate();
  } catch (error) {
    showError(error.message);
  }
})();
