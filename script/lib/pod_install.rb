# frozen_string_literal: true

require_relative 'deadline'

# What CocoaPods prints when no spec source it knows of has the version a Podfile asks for. On a Mac
# whose cached CDN index predates a release (a new Facebook SDK, say), that's a stale index.
POD_SPEC_MISSING = 'None of your spec sources contain a spec satisfying'

def pod_install(pod = 'pod')
  out, status = capture_with_deadline({}, [pod, 'install'], nil, stream: true)
  return if status.success?
  raise "pod install failed (exit #{status.exitstatus})" unless out.include?(POD_SPEC_MISSING)

  puts 'pod install: a spec is missing from the local pod index; retrying with --repo-update'
  _, status = capture_with_deadline({}, [pod, 'install', '--repo-update'], nil, stream: true)
  raise "pod install --repo-update failed (exit #{status.exitstatus})" unless status.success?
end
