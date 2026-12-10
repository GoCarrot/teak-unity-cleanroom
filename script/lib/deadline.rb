# frozen_string_literal: true

require 'open3'

# Runs cmd to the end and returns [output, status], or [output, nil] when it ran past seconds: its whole
# process group is stopped then, so a child stuck on the device can't hold the caller up forever.
def capture_with_deadline(env, cmd, seconds)
  stdin, out, wait = Open3.popen2e(env, *cmd, pgroup: true)
  stdin.close
  reader = Thread.new { out.read }
  unless wait.join(seconds)
    # INT first, so xcodebuild can stop its test runner; then KILL whatever of the group is left, which
    # may outlive the leader.
    [['INT', 10], ['KILL', 5]].each do |signal, grace|
      Process.kill(signal, -wait.pid)
      wait.join(grace)
    rescue Errno::ESRCH
      nil
    end
    return [reader.join(5) ? reader.value.to_s : '', nil]
  end
  [reader.value.to_s, wait.value]
end
