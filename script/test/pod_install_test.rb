# frozen_string_literal: true

# ruby script/test/pod_install_test.rb
require 'minitest/autorun'
require 'tmpdir'
require_relative '../lib/pod_install'

class PodInstallTest < Minitest::Test
  def setup
    @dir = Dir.mktmpdir
    @calls = File.join(@dir, 'calls')
  end

  def teardown
    FileUtils.remove_entry(@dir)
  end

  # A stand-in for `pod` that logs its arguments, then prints and exits as the given script says.
  def fake_pod(body)
    path = File.join(@dir, 'pod')
    File.write(path, "#!/bin/sh\necho \"$*\" >> #{@calls}\n#{body}\n")
    File.chmod(0o755, path)
    path
  end

  def calls
    File.readlines(@calls, chomp: true)
  end

  def test_a_clean_install_runs_once
    capture_io { pod_install(fake_pod('exit 0')) }
    assert_equal ['install'], calls
  end

  def test_a_missing_spec_retries_with_repo_update
    pod = fake_pod(<<~SH)
      case "$*" in
        *--repo-update*) exit 0 ;;
        *) echo "None of your spec sources contain a spec satisfying the dependency: \\`FBSDKCoreKit (~> 19.0)\\`."; exit 31 ;;
      esac
    SH
    capture_io { pod_install(pod) }
    assert_equal ['install', 'install --repo-update'], calls
  end

  def test_any_other_failure_raises_without_a_retry
    pod = fake_pod('echo "[!] Unable to find a target named Foo"; exit 1')
    capture_io { assert_raises(RuntimeError) { pod_install(pod) } }
    assert_equal ['install'], calls
  end

  def test_a_spec_still_missing_after_the_update_raises
    pod = fake_pod('echo "None of your spec sources contain a spec satisfying the dependency"; exit 31')
    capture_io { assert_raises(RuntimeError) { pod_install(pod) } }
    assert_equal ['install', 'install --repo-update'], calls
  end
end
