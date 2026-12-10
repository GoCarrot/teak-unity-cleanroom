# frozen_string_literal: true

# ruby script/test/run_log_watch_test.rb
require 'minitest/autorun'
require_relative '../lib/run_log_watch'

class RunLogWatchTest < Minitest::Test
  def test_failures_before_the_first_good_read_dont_count
    watch = RunLogWatch.new(limit: 3)
    10.times { watch.record(false) }
    refute watch.blind?
  end

  def test_blind_after_limit_failures_in_a_row_once_reads_worked
    watch = RunLogWatch.new(limit: 3)
    watch.record(true)
    2.times { watch.record(false) }
    refute watch.blind?
    watch.record(false)
    assert watch.blind?
  end

  def test_failures_after_a_reset_dont_count_until_a_good_read
    watch = RunLogWatch.new(limit: 3)
    watch.record(true)
    2.times { watch.record(false) }
    watch.reset
    10.times { watch.record(false) }
    refute watch.blind?
  end

  def test_a_good_read_starts_the_count_over
    watch = RunLogWatch.new(limit: 3)
    watch.record(true)
    2.times { watch.record(false) }
    watch.record(true)
    2.times { watch.record(false) }
    refute watch.blind?
  end
end
