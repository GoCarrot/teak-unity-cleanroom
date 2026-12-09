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

  # The child is stuck the way a one-shot xcodebuild is when the device stops answering.
  def test_a_command_past_its_deadline_is_stopped_with_its_children
    started = Time.now
    out, status = capture_with_deadline({}, ['sh', '-c', 'echo begun; sleep 60 & wait'], 1)
    assert_nil status
    assert_equal "begun\n", out
    assert_operator Time.now - started, :<, 20
    refute system('pgrep', '-f', 'sleep 60', out: File::NULL), 'the stuck child is still running'
  end
end
