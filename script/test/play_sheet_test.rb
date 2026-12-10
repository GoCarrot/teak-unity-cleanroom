# frozen_string_literal: true

# ruby script/test/play_sheet_test.rb
require 'minitest/autorun'
require_relative '../lib/play_sheet'

# The fixtures are uiautomator dumps from a Pixel 6a (Android 17 preview) on a license tester account,
# taken during one test purchase on 2026-12-10.
class PlaySheetTest < Minitest::Test
  FIXTURES = File.join(__dir__, 'fixtures', 'play-sheet')

  def fixture(name) = File.read(File.join(FIXTURES, "#{name}.xml"))

  def read(xml) = PlaySheet.read(REXML::Document.new(xml))

  def test_buys_on_a_test_sheet_with_the_always_approves_card
    state, node = read(fixture('test-card'))
    assert_equal :buy, state
    assert_equal '1-tap buy', node.attributes['text']
  end

  # The sheet opens on the account's last method; a slow card would leave the purchase pending.
  def test_switches_off_another_test_card_first
    state, node = read(fixture('slow-card'))
    assert_equal :switch, state
    assert_equal 'Slow test card, approves after a few minutes', node.attributes['text']
  end

  def test_picks_the_always_approves_card_from_the_method_list
    state, node = read(fixture('payment-methods'))
    assert_equal :methods, state
    assert_equal PlaySheet::TEST_CARD, node.attributes['text']
  end

  def test_waits_while_processing
    assert_equal [:wait], read(fixture('processing'))
  end

  def test_dismisses_the_play_points_offer_after_paying
    state, node = read(fixture('payment-successful'))
    assert_equal :done, state
    assert_equal 'Not now', node.attributes['text']
  end

  def test_another_apps_screen_is_no_play_screen
    assert_equal [:none], read(fixture('permission-prompt'))
  end

  # Without the notice it may not be a test purchase, so nothing is tapped.
  def test_refuses_a_sheet_without_the_test_order_notice
    xml = fixture('test-card').gsub(PlaySheet::TEST_NOTICE, 'Pay with your card')
    refute_equal fixture('test-card'), xml
    state, reason = read(xml)
    assert_equal :refuse, state
    assert_match(/no test-order notice/, reason)
  end

  def test_refuses_a_sheet_on_a_card_that_isnt_a_test_card
    xml = fixture('test-card').gsub(PlaySheet::TEST_CARD, 'Visa-1234')
    refute_equal fixture('test-card'), xml
    state, reason = read(xml)
    assert_equal :refuse, state
    assert_match(/isn't a test card/, reason)
  end

  def test_method_list_without_the_always_approves_card_has_nothing_to_tap
    xml = fixture('payment-methods').gsub(PlaySheet::TEST_CARD, 'Visa-1234')
    assert_equal [:methods, nil], read(xml)
  end
end
