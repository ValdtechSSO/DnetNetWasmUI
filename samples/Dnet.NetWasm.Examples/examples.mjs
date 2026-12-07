// The examples' browser functions, imported with [JSImport] (module "examples.browser").
// <snippet name="examples-js">
export function setTheme(name) {
  document.documentElement.dataset.dnetTheme = name;
}

export async function fetchBytes(url) {
  const response = await fetch(new URL(url, document.baseURI));
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return new Uint8Array(await response.arrayBuffer());
}
// </snippet>
