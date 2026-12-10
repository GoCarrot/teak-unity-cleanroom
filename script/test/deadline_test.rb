# frozen_string_literal: true

# ruby script/test/deadline_test.rb
require 'minitest/autorun'
require_relative '../lib/deadline'

class DeadlineTest < Minitest::Test
  def test_a_command_that_finishes_returns_its_output_and_status
    out, status = capture_with_deadline({}, ['sh', '-c', 'echo hi'], 10)
    assert_equal "hi\n", out
    assert status.success?
  end

  def test_a_streamed_command_prints_each_line_and_still_returns_it
    out = status = nil
    printed, = capture_io { out, status = capture_with_deadline({}, ['sh', '-c', 'echo one; echo two'], nil, stream: true) }
    assert_equal "one\ntwo\n", printed
    assert_equal "one\ntwo\n", out
    assert status.success?
  end

  # The child is stuck the way a one-shot xcodebuild is when the device stops answering.
  def test_a_command_past_its_deadline_is_stopped_with_its_children
    started = Time.now
    out, status = capture_with_deadline({}, ['sh', '-c', 'sleep 60 & echo "child $!"; wait'], 1)
    assert_nil status
    child = out[/child (\d+)/, 1]
    assert child, 'the command never started its child'
    assert_operator Time.now - started, :<, 20
    # By pid, not by name: other sessions on this Mac run sleeps of their own.
    assert_raises(Errno::ESRCH, 'the stuck child is still running') { Process.kill(0, child.to_i) }
  end
end
