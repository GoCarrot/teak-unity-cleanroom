// A page that does what it's told and records each call. `actions` return nothing; `reads` is what
// each question answers.
export function fakePage(actions, reads) {
  const page = { calls: [] };
  for (const name of [...actions, ...Object.keys(reads)]) {
    page[name] = async () => { page.calls.push(name); return reads[name]; };
  }
  return page;
}
