// What a run does on Instagram. Its iPhone app draws no card until a link is sent, and the web isn't
// checked yet, so this sends it, to the account's own chat only, and unsends it. `instagram` is the
// page itself.
import { Stuck, requireDraft, requireOwnAccount, withCleanUp } from './guards.mjs';

export async function preview(instagram, { url, user, shot, log }) {
  await instagram.open();
  await requireOwnAccount(instagram, user);
  await instagram.openOwnChat(user);
  // Everyone the open chat names. Anyone but the account itself and nothing is typed.
  const names = await instagram.chatNames();
  if (names.length !== 1 || names[0] !== user) {
    throw new Stuck(`the open chat is with ${names.join(', ') || 'nobody it names'}, not ${user} alone, so nothing was sent`);
  }

  let sending = false;
  const cleanUp = async () => {
    if (sending) {
      const gone = await instagram.unsend(url);
      log(`[driver] instagram: ${gone ? 'unsent' : "unsend failed, the link is still in the account's own chat"}`);
    }
    await instagram.clearDraft();
  };
  await withCleanUp(cleanUp, async () => {
    await instagram.type(url);
    requireDraft(await instagram.draft(), url);
    sending = true;  // from here it may be in the chat, even if the click fails
    await instagram.send();
    if (!await instagram.hasSent(url)) throw new Stuck("the link didn't show as sent");
    log(`[driver] instagram: link card ${await instagram.hasCard(url) ? 'shown' : 'not shown'}`);
    await instagram.screenshotSent(url, shot);
  }, log);
}
