// What a run does in Messenger on the web. `messenger` finds and works the page; this decides what
// may be done with it.
import { Stuck } from './guards.mjs';

// Opens the thread with `thread` (the Page's name) and prints the buttons in it as Messenger gives
// them: each link's title and href (an l.facebook.com wrapper included, so the redirect is part of
// what gets claimed), and where each template button titled `button` opens. Sends and accepts nothing.
export async function read(messenger, { thread, button = 'Claim reward', shot, log }) {
  if (!thread) throw new Stuck('CLEANROOM_MESSENGER_THREAD is needed, so nothing was read');
  await messenger.open();
  const blocked = await messenger.asksForPinOrRestore();
  if (blocked) throw new Stuck(`Messenger asks for ${blocked} before it shows any thread, so nothing was read`);
  const folder = await messenger.openThread(thread);
  log(`[driver] messenger: thread with ${thread} is in ${folder}`);
  const buttons = await messenger.buttons(button);
  if (buttons.length === 0) throw new Stuck(`no buttons in the thread with ${thread}`);
  for (const { title, href } of buttons) log(`[driver] messenger: button "${title}" -> ${href}`);
  await messenger.screenshotThread(shot);
}
