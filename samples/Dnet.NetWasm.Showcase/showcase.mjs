// Browser preferences that belong to the demo application, as in the Blazor sample (MainLayout and
// theming-playground.js): the theme and language live on <html>, in localStorage ("dnet.theme",
// "dnet.language") and in the ?theme= / ?lang= query, which also lets tests pick them.
const themes = ["light", "dark", "liquid-glass", "liquid-glass-dark", "modern", "compact", "high-contrast"];
const query = new URLSearchParams(location.search);

function stored(name) { try { return localStorage.getItem(name); } catch { return null; } }

export function getTheme() {
  const requested = query.get("theme") ?? stored("dnet.theme");
  if (requested === "") return "light";
  return themes.includes(requested) ? requested : "liquid-glass";
}

export function getLanguage() {
  const requested = query.get("lang") || stored("dnet.language") || "";
  return requested && requested.toLowerCase().startsWith("en") ? "en-US" : "es-ES";
}

// Light is the default token set: like the Blazor sample, it is stored and applied as an empty value.
export function setTheme(theme) {
  const value = theme === "light" ? "" : theme;
  document.documentElement.dataset.dnetTheme = value;
  try { localStorage.setItem("dnet.theme", value); } catch { }
}

export function setLanguage(culture) {
  document.documentElement.lang = culture;
  try { localStorage.setItem("dnet.language", culture); } catch { }
}

// The sample's contacts (wwwroot/sample-data/person_500.json, copied from the Blazor sample). Parsed here and handed
// to .NET as one string (fields separated by U+001F, people by U+001E), so the demo needs no JSON serializer.
export async function loadPeople(url) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`HTTP ${response.status} for ${url}`);
  const people = await response.json();
  return people.map(p => [p.name ?? "", p.company ?? "", p.address ?? "", p.eyeColor ?? "", p.email ?? "", p.isActive ? "1" : ""].join("\u001f")).join("\u001e");
}

// The theme studio (/theming), from the Blazor sample's theming-playground.js and dnetinterop: it reads the document's
// theme settings, overrides three custom properties on <html> and copies the resulting CSS.
function toHexColor(value) {
  const color = value.trim();
  const shortHex = /^#([\da-f]{3})(?:[\da-f])?$/i.exec(color);
  if (shortHex) return `#${[...shortHex[1]].map(channel => channel + channel).join("")}`.toLowerCase();
  const fullHex = /^#([\da-f]{6})(?:[\da-f]{2})?$/i.exec(color);
  if (fullHex) return `#${fullHex[1]}`.toLowerCase();

  const probe = document.createElement("span");
  probe.style.color = color;
  probe.style.display = "none";
  document.documentElement.appendChild(probe);
  const resolved = getComputedStyle(probe).color;
  probe.remove();

  const rgb = /^rgba?\(([^)]+)\)$/i.exec(resolved);
  if (rgb) {
    const channels = rgb[1].split(/[\s,\/]+/).slice(0, 3);
    return `#${channels.map(channel => {
      const number = parseFloat(channel) * (channel.endsWith("%") ? 2.55 : 1);
      return Math.round(Math.max(0, Math.min(255, number))).toString(16).padStart(2, "0");
    }).join("")}`;
  }

  // CSS Color 4 values can remain in their original space after computation.
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = 1;
  const context = canvas.getContext("2d", { willReadFrequently: true });
  context.fillStyle = resolved;
  context.fillRect(0, 0, 1, 1);
  return `#${Array.from(context.getImageData(0, 0, 1, 1).data).slice(0, 3)
    .map(channel => channel.toString(16).padStart(2, "0")).join("")}`;
}

// The settings as "theme|#rrggbb|space unit|radius", so .NET needs no JSON serializer.
export function readThemeSettings() {
  const root = document.documentElement;
  const styles = getComputedStyle(root);
  const radius = styles.getPropertyValue("--dnet-btn-radius").trim()
    || styles.getPropertyValue("--dnet-button-border-radius").trim()
    || styles.getPropertyValue("--dnet-sys-radius-pill").trim();
  return [root.dataset.dnetTheme || "", toHexColor(styles.getPropertyValue("--dnet-sys-primary")),
    parseInt(styles.getPropertyValue("--dnet-sys-space-unit"), 10), parseInt(radius, 10)].join("|");
}

export function setThemeProperty(name, value) {
  document.documentElement.style.setProperty(name, value);
}

export function resetThemeOverrides() {
  const style = document.documentElement.style;
  style.removeProperty("--dnet-sys-primary");
  style.removeProperty("--dnet-sys-space-unit");
  style.removeProperty("--dnet-btn-radius");
}

export async function copyText(text) {
  await navigator.clipboard.writeText(text);
  return "copied";
}
