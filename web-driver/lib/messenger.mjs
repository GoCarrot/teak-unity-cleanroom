// What a run does on Messenger: types the link in the account's own chat and doesn't send it. Whether
// the web draws a card before sending isn't checked yet. `messenger` is the page itself.
import { Stuck, requireDraft, requireOwnAccount, withCleanUp } from './guards.mjs';

export async function preview(messenger, { url, name, shot, log }) {
  await messenger.open();
  await requireOwnAccount(messenger, name);
  await messenger.openOwnChat();
  // An account's chat with itself has its own id. Names aren't unique, so the name alone won't do.
  const [thread, account, title] =
    [await messenger.threadId(), await messenger.accountId(), await messenger.chatName()];
  if (!account || thread !== account || title !== name) {
    throw new Stuck(`the open chat (${title}) isn't ${name}'s own, so nothing was typed`);
  }

  await withCleanUp(() => messenger.clearDraft(), async () => {
    await messenger.type(url);
    requireDraft(await messenger.draft(), url);
    log(`[driver] messenger: link card ${await messenger.hasCard(url) ? 'shown' : 'not shown'}`);
    await messenger.screenshotDraft(shot);
  }, log);
}
