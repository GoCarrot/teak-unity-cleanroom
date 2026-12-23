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

// One comment on one post of the test Page, then a screenshot of it. Nothing is typed unless the
// signed-in account is `name` and the post's author is `pageName`, so a wrong link can't comment on
// somebody else's post.
export async function comment(facebook, { postUrl, pageName, text, name, shot, log }) {
  if (!postUrl || !pageName || !text) {
    throw new Stuck('CLEANROOM_COMMENT_URL, CLEANROOM_COMMENT_PAGE_NAME and CLEANROOM_COMMENT_TEXT are all needed, so nothing was commented');
  }
  await facebook.open();
  await requireOwnAccount(facebook, name);
  await facebook.openPost(postUrl);
  const author = await facebook.postAuthor();
  if (author !== pageName) {
    throw new Stuck(`the post's author is ${author ? `"${author}"` : 'unknown'}, not ${pageName}, so nothing was commented`);
  }
  const before = await facebook.countComments(text);
  await facebook.typeComment(text);
  const typed = (await facebook.commentDraft()).trim();
  if (typed !== text) throw new Stuck(`the comment box holds "${typed}", not the comment, so it wasn't sent`);
  await facebook.sendComment();
  if (await facebook.countComments(text) <= before) {
    throw new Stuck("the new comment isn't on the post; it may still have gone up");
  }
  log('[driver] facebook-comment: comment is on the post');
  await facebook.screenshotComment(text, shot);
}
