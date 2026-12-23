// What a run does in Messenger on the web. `messenger` finds and works the page; this decides what
// may be done with it.
import { Stuck } from './guards.mjs';

// Opens the thread with `thread` (the Page's name) and prints every button in it, oldest first, as
// Messenger gives them: each link's title and its href, the l.facebook.com wrapper included, so the redirect is part
// of what gets claimed. Sends nothing.
export async function read(messenger, { thread, shot, log }) {
  if (!thread) throw new Stuck('CLEANROOM_MESSENGER_THREAD is needed, so nothing was read');
  await messenger.open();
  const blocked = await messenger.asksForPinOrRestore();
  if (blocked) throw new Stuck(`Messenger asks for ${blocked} before it shows any thread, so nothing was read`);
  await messenger.openThread(thread);
  const buttons = await messenger.buttons();
  if (buttons.length === 0) throw new Stuck(`no buttons in the thread with ${thread}`);
  for (const { title, href } of buttons) log(`[driver] messenger: button "${title}" -> ${href}`);
  await messenger.screenshotThread(shot);
}
