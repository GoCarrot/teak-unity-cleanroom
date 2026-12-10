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

  # The runner knows the kill came too late to test anything; the app's Passed mustn't hide that.
  def test_a_test_the_runner_failed_stays_failed_when_the_app_passes_it
    log = feed(SuiteLog.new, *listed('tests', %w[Background Logout]), 'begin Background', 'runner kill-relaunch 4 at=1')
    log.fail_current('the kill landed 12.0s after the request, wanted 4s')
    feed(log, 'resumed Background', 'result Background: Passed', 'begin Logout', 'result Logout: Passed')
    assert_equal [%w[Background Failed], %w[Logout Passed]], statuses(log)
    assert_equal 'the kill landed 12.0s after the request, wanted 4s', log.entries.first.note
  end

  def test_a_runner_line_gives_its_action_args_and_the_app_time
    action, args, at = SuiteLog.runner_request('[Test Driver] runner kill-relaunch 4 at=1700000000000')
    assert_equal ['kill-relaunch', '4', Time.at(1_700_000_000)], [action, args, at]
  end

  # The app's time isn't an argument, even when the action has none.
  def test_a_runner_line_without_args_has_no_args
    assert_equal ['kill', nil], SuiteLog.runner_request('[Test Driver] runner kill at=1700000000000').first(2)
    assert_equal ['online', nil, nil], SuiteLog.runner_request('[Test Driver] runner online')
  end

  # The line is read late; only what's left of the delay is waited out.
  def test_a_kill_waits_out_what_is_left_of_the_delay
    at = Time.at(1_700_000_000)
    assert_equal [2.5, nil, nil], SuiteLog.kill_wait('4', at, at + 1.5)
    assert_equal [0, nil, nil], SuiteLog.kill_wait(nil, at, at + 1.5)
  end

  # A device clock ahead of this Mac's mustn't push the kill past the delay.
  def test_a_kill_never_waits_longer_than_the_delay
    at = Time.at(1_700_000_000)
    assert_equal [4.0, nil, nil], SuiteLog.kill_wait('4', at, at - 3)
  end

  def test_a_kill_read_more_than_a_second_past_the_delay_fails_the_test
    at = Time.at(1_700_000_000)
    assert_equal [0, 12.0, 'the kill landed 12.0s after the request, wanted 4s'], SuiteLog.kill_wait('4', at, at + 12)
    assert_equal [0, nil, nil], SuiteLog.kill_wait('4', at, at + 5)
  end

  def started_on_the_old_build
    feed(SuiteLog.new, *listed('tests', %w[Identify Upgrade SK1]),
         'begin Identify', 'result Identify: Passed', 'begin Upgrade', 'runner upgrade')
  end

  # The upgraded build has a test the first one didn't; it has to show in the results.
  def test_a_resume_on_a_longer_list_keeps_the_results_and_adds_the_new_tests
    log = feed(started_on_the_old_build, *listed('tests after resume', %w[Identify Upgrade SK1 SK2]),
               'resumed Upgrade', 'result Upgrade: Passed', 'begin SK1', 'result SK1: Passed',
               'begin SK2', 'result SK2: Failed')
    assert_equal [%w[Identify Passed], %w[Upgrade Passed], %w[SK1 Passed], %w[SK2 Failed]], statuses(log)
    assert_nil log.list_error
  end

  def test_a_resume_on_the_same_list_changes_nothing
    log = feed(started_on_the_old_build, *listed('tests after resume', %w[Identify Upgrade SK1]),
               'resumed Upgrade', 'result Upgrade: Passed')
    assert_equal [%w[Identify Passed], %w[Upgrade Passed], ['SK1', nil]], statuses(log)
    assert_nil log.list_error
  end

  # Every resume relists the tests, and the runner's failure has to outlast that.
  def test_a_test_the_runner_failed_stays_failed_across_a_relist
    log = feed(SuiteLog.new, *listed('tests', %w[Identify Background Logout]), 'begin Identify', 'result Identify: Passed',
               'begin Background', 'runner kill-relaunch 4 at=1')
    log.fail_current('the kill landed 866.1s after the request, wanted 4s')
    feed(log, *listed('tests after resume', %w[Identify Background Logout]), 'resumed Background',
         'result Background: Passed')
    assert_equal [%w[Identify Passed], %w[Background Failed], ['Logout', nil]], statuses(log)
    assert_equal 'the kill landed 866.1s after the request, wanted 4s', log.entries[1].note
  end

  def test_a_list_that_differs_before_the_resumed_test_is_an_error
    log = feed(started_on_the_old_build, *listed('tests after resume', %w[Login Upgrade SK1]), 'resumed Upgrade')
    assert_match(/differs from the first one before "Upgrade"/, log.list_error)
  end

  # The lines Test.Skip logs when the runner doesn't offer what a test needs.
  def skipped(name, action) = ["begin #{name}", "result #{name}: Skipped (the runner can't #{action})"]

  def test_a_test_skipped_for_an_action_the_runner_withheld_is_not_run_with_the_reason
    log = feed(SuiteLog.new(withheld: { 'purchase-sheet' => 'iPad purchase (Touch ID)' }),
               *listed('tests', ['SK1 Purchase Posts', 'Logout']),
               *skipped('SK1 Purchase Posts', 'purchase-sheet'), 'begin Logout', 'result Logout: Passed')
    assert_equal [['SK1 Purchase Posts', 'Not run'], %w[Logout Passed]], statuses(log)
    assert_equal 'not run: iPad purchase (Touch ID)', log.entries.first.note
  end

  def test_a_test_skipped_for_any_other_missing_action_stays_skipped
    log = feed(SuiteLog.new(withheld: { 'purchase-sheet' => 'iPad purchase (Touch ID)' }),
               *listed('tests', ['Tap Link']), *skipped('Tap Link', 'tap-link'))
    assert_equal [['Tap Link', 'Skipped']], statuses(log)
    assert_nil log.entries.first.note
  end
end
