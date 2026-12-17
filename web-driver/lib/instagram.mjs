// What a run does on Instagram. It draws no card until a link is sent, so this sends it, to the
// account's own chat only, and unsends it. `instagram` is the page itself.
import { Stuck, requireDraft, requireOwnAccount, withCleanUp } from './guards.mjs';

export async function preview(instagram, { url, user, shot, log }) {
  await instagram.open();
  await requireOwnAccount(instagram, user);
  await instagram.openOwnChat(user);
  // The account's chat with itself: nobody else in it, and its id is the account's own messaging id.
  // Anything missing or different and nothing is typed.
  const chat = await instagram.chat();
  if (chat.viewer !== user || chat.group !== false || chat.others?.length !== 0 || !chat.id || chat.id !== chat.ownId) {
    const with_ = chat.others?.length ? ` with ${chat.others.join(', ')}` : '';
    throw new Stuck(`the open chat${with_} isn't ${user}'s own, so nothing was sent`);
  }

  let sending = false;
  const cleanUp = async () => {
    if (sending) {
      const gone = await instagram.unsend(url).catch((error) => {
        log(`[driver] instagram: unsend stopped: ${error.message.split('\n')[0]}`);
        return false;
      });
      log(`[driver] instagram: ${gone ? 'unsent' : "unsend failed, the link is still in the account's own chat"}`);
    }
    await instagram.clearDraft();
  };
  await withCleanUp(cleanUp, async () => {
    await instagram.listDrawn(url);
    await instagram.type(url);
    requireDraft(await instagram.draft(), url);
    sending = true;  // from here it may be in the chat, even if the click fails
    await instagram.send(url);
    if (!await instagram.hasSent(url)) throw new Stuck("the link didn't show as sent");
    log(`[driver] instagram: link card ${await instagram.hasCard(url) ? 'shown' : 'not shown'}`);
    await instagram.screenshotSent(url, shot);
  }, log);
}
