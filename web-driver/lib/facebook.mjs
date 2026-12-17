// What a run does on Facebook. `facebook` is the page itself: it finds and works the controls, and
// this decides what may be done with them.
import { Stuck, requireDraft, requireOwnAccount, withCleanUp } from './guards.mjs';

// The link's card in a new post, which is then discarded.
export async function preview(facebook, { url, name, shot, log }) {
  await facebook.open();
  await requireOwnAccount(facebook, name);
  await facebook.openComposer();
  await withCleanUp(() => facebook.discard(), async () => {
    await facebook.type(url);
    requireDraft(await facebook.draft(), url);
    log(`[driver] facebook: link card ${await facebook.hasCard() ? 'shown' : 'not shown'}`);
    await facebook.screenshotDraft(shot);
  }, log);
}

// Posts the URL where only the account can see it, and screenshots the post.
export async function post(facebook, { url, name, shot, log }) {
  await facebook.open();
  await requireOwnAccount(facebook, name);
  const before = await facebook.countPosts(url);
  await facebook.openComposer();
  let posted = false;
  await withCleanUp(async () => { if (!posted) await facebook.discard(); }, async () => {
    await facebook.type(url);
    requireDraft(await facebook.draft(), url);
    await facebook.hasCard();  // a post made before the card loads goes up without one
    await facebook.chooseOnlyMe();
    // Read back from where Post is: anything but Only me, or a second place to share to, and nothing
    // is posted.
    const audience = await facebook.audience();
    if (audience !== 'Only me' || await facebook.sharesElsewhere()) {
      throw new Stuck(`the post isn't set to Only me alone (audience: ${audience}), so it wasn't posted`);
    }
    log('[driver] facebook-post: audience reads Only me, posting');
    posted = true;  // there's no draft to discard once Post is clicked
    await facebook.post();
    const made = await facebook.showNewPost(url, before);
    // Read back from the post itself, in case Facebook gave it another audience than the composer's.
    if (made.audience !== 'Only me') {
      throw new Stuck(`THE POST'S AUDIENCE IS ${made.audience ?? 'UNKNOWN'}, not Only me: check or delete it by hand`);
    }
    log(`[driver] facebook-post: link card ${made.card ? 'shown' : 'not shown'}`);
    await facebook.screenshotPost(shot);
  }, log);
}
