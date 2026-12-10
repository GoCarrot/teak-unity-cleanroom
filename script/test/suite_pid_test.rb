# frozen_string_literal: true

# ruby script/test/suite_pid_test.rb
require 'minitest/autorun'
require_relative '../lib/suite_pid'

class SuitePidTest < Minitest::Test
  def started
    pids = SuitePid.new
    assert_equal :feed, pids.line_from('100')
    pids
  end

  def test_the_first_process_to_log_is_the_suites
    pids = started
    assert_equal '100', pids.pid
    assert_equal :feed, pids.line_from('100')
  end

  # Without a handoff a new process is the app coming back on its own, and the suite would start over.
  def test_a_new_process_without_a_handoff_is_a_relaunch
    pids = started
    assert_equal :relaunched, pids.line_from('200')
    assert_equal :relaunched, pids.line_from('100')
    assert pids.relaunched?
  end

  def test_after_a_handoff_the_new_process_carries_on_and_the_old_ones_late_lines_drop
    pids = started
    pids.handoff!
    assert_equal :feed, pids.line_from('100')
    assert_equal :feed, pids.line_from('200')
    assert_equal '200', pids.pid
    refute pids.handoff?
    assert_equal :drop, pids.line_from('100')
    refute pids.relaunched?
  end

  # One handoff adopts one process; a third is a relaunch again.
  def test_a_handoff_adopts_only_one_process
    pids = started
    pids.handoff!
    pids.line_from('200')
    assert_equal :relaunched, pids.line_from('300')
  end

  def test_a_cancelled_handoff_adopts_nothing
    pids = started
    pids.handoff!
    pids.cancel_handoff!
    assert_equal :relaunched, pids.line_from('200')
  end
end
