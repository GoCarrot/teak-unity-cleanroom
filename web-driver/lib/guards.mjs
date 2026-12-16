// A step that can't go on. Its message is the run's note for the app.
export class Stuck extends Error {}

// The profile is signed in by hand, so check who it is before anything is typed.
export async function requireOwnAccount(site, name) {
  const signedIn = await site.signedInName();
  if (signedIn !== name) {
    throw new Stuck(`the signed-in account is ${signedIn ? `"${signedIn}"` : 'unknown'}, not ${name}, so nothing was done`);
  }
}

// The composer can end up holding something other than the URL.
export function requireDraft(draft, url) {
  if (draft.trim() !== url) throw new Stuck(`the composer holds "${draft.trim()}", not the URL`);
}

// Runs cleanUp after body, whether or not body failed. A clean-up that fails after body did is only
// logged, so it doesn't hide why.
export async function withCleanUp(cleanUp, body, log) {
  let failed = true;
  try {
    await body();
    failed = false;
  } finally {
    await cleanUp().catch((error) => {
      if (!failed) throw error;
      log(`[driver] clean-up failed too: ${error.message}`);
    });
  }
}
