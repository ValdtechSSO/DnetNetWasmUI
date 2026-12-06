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
