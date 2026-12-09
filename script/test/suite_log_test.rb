# frozen_string_literal: true

# ruby script/test/suite_log_test.rb
require 'minitest/autorun'
require_relative '../lib/suite_log'

class SuiteLogTest < Minitest::Test
  def feed(log, *lines)
    lines.each { |line| log.feed("[Test Driver] #{line}") }
    log
  end

  def listed(header, names)
    ["#{header}: #{names.size}", *names.map { |n| "test #{n}" }]
  end

  def statuses(log) = log.entries.map { |e| [e.name, e.status] }

  def handed_off
    feed(SuiteLog.new, *listed('tests', %w[Identify Resume Logout]),
         'begin Identify', 'result Identify: Failed', 'begin Resume', 'runner kill-relaunch')
  end

  # A relaunch that starts the list over would otherwise drop Identify's failure.
  def test_a_second_test_list_after_tests_ran_is_a_restart_and_keeps_the_results
    log = feed(handed_off, *listed('tests', %w[Identify Resume Logout]), 'begin Identify')
    assert_match(/started the suite over/, log.restart_error)
    assert_equal [%w[Identify Failed], %w[Resume Running], ['Logout', nil]], statuses(log)
  end

  def test_a_resume_the_app_refused_is_a_restart
    log = feed(handed_off, %(can't resume "Resume" at 1, it isn't in this build's test list there))
    assert_match(/can't resume "Resume"/, log.restart_error)
  end

  def test_a_resume_that_works_is_not_a_restart
    log = feed(handed_off, 'resumed Resume', 'result Resume: Passed', 'begin Logout', 'result Logout: Passed')
    assert_nil log.restart_error
    assert_equal [%w[Identify Failed], %w[Resume Passed], %w[Logout Passed]], statuses(log)
  end
end
