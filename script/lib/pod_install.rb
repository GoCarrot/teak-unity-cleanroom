# frozen_string_literal: true

require 'open3'

# What CocoaPods prints when no spec source it knows of has the version a Podfile asks for. On a Mac
# whose cached CDN index predates a release (a new Facebook SDK, say), that's a stale index.
POD_SPEC_MISSING = 'None of your spec sources contain a spec satisfying'

# Runs `pod install` in the current directory. If it fails because a spec is missing, it runs once
# more with --repo-update. Any other failure raises without a retry.
def pod_install(pod = 'pod')
  out, status = run_pod(pod, 'install')
  return if status.success?
  raise "pod install failed (exit #{status.exitstatus})" unless out.include?(POD_SPEC_MISSING)

  puts 'pod install: a spec is missing from the local pod index; retrying with --repo-update'
  _, status = run_pod(pod, 'install', '--repo-update')
  raise "pod install --repo-update failed (exit #{status.exitstatus})" unless status.success?
end

# Streams the command's output as it runs and returns it along with the exit status.
def run_pod(pod, *args)
  out = +''
  status = Open3.popen2e(pod, *args) do |stdin, io, wait|
    stdin.close
    io.each_line do |line|
      print line
      out << line
    end
    wait.value
  end
  [out, status]
end
