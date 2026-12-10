# frozen_string_literal: true

require 'open3'

# The loop script/ios-builds and script/android-builds share: run rake tasks once per Unity editor,
# with each step's output in its own log, and put back the project files each editor rewrites.
module EditorBuilds
  module_function

  def git(*args)
    out, status = Open3.capture2('git', *args)
    raise "git #{args.join(' ')} failed" unless status.success?

    out
  end

  # package:download runs git clean, and each editor rewrites tracked project files that are put back
  # afterwards, so a tracked change would be lost. Exits 2 when there is one.
  def refuse_tracked_changes!
    return if git('status', '--porcelain', '--untracked-files=no').empty?

    warn 'Commit or revert tracked changes first: the build resets the tree between editors.'
    exit 2
  end

  def say(tag, message)
    puts "[#{tag}] #{message}"
    $stdout.flush
  end

  # Runs the tasks with their output in log. On failure prints the log's end and exits 1.
  def rake(tag, env, *tasks, log:)
    say tag, "rake #{tasks.join(' ')} (log #{log})"
    return if system(env, 'bundle', 'exec', 'rake', *tasks, out: log, err: %i[child out])

    say tag, "failed; the end of #{log}:"
    puts File.readlines(log).last(30)
    exit 1
  end

  def restore_tracked_files
    changed = git('diff', '--name-only').split("\n")
    system('git', 'checkout', 'HEAD', '--', *changed) unless changed.empty?
  end
end
