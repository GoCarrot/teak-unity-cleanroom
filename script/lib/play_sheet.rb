# frozen_string_literal: true

require 'rexml/document'

# Reads Google Play's purchase screens from a uiautomator dump, for script/android-suite.
#
# Buy is tapped only on a sheet that shows Play's test-order notice with "Test card, always approves"
# picked. A license tester's sheet opens on the last method they used, so another test card is
# switched first. Anything else isn't a purchase the runner should make.
module PlaySheet
  VENDING = 'com.android.vending'
  TEST_NOTICE = 'This is a test order, you will not be charged.'
  TEST_CARD = 'Test card, always approves'
  BUY = ['1-tap buy', 'Buy'].freeze
  # Play's other test instruments; a real card or Play balance isn't one.
  TEST_METHOD = /\A(Slow test card|Test card|Test instrument),/

  # What the screen is, and the node to tap for it:
  #   [:none]             no Play screen
  #   [:buy, node]        a test sheet on the always-approves card: Buy
  #   [:switch, node]     a test sheet on another test card: its row, which opens the method list
  #   [:methods, node]    the method list: the always-approves card, or nil if it isn't listed
  #   [:done, node]       "Payment successful": "Not now" on its Play Points offer, or nil
  #   [:wait]             Play is processing
  #   [:refuse, reason]   a Play screen to back out of without buying
  #   [:other, texts]     a Play screen this doesn't know
  def self.read(doc)
    nodes = REXML::XPath.match(doc, "//node[@package='#{VENDING}']")
    return [:none] if nodes.empty?

    texts = nodes.map { |n| n.attributes['text'].to_s }.reject(&:empty?)
    find = ->(text) { nodes.find { |n| n.attributes['text'] == text } }

    return [:done, find['Not now']] if find['Payment successful']
    return [:methods, find[TEST_CARD]] if find['Payment methods']
    return [:wait] if texts == ['Processing']
    return [:refuse, 'Play says the item is already owned'] if texts.any? { |t| t =~ /already own/i }

    buy = BUY.map(&find).compact.first
    return [:other, texts] unless buy
    return [:refuse, "no test-order notice on the sheet: #{texts.join(' | ')}"] unless find[TEST_NOTICE]
    return [:buy, buy] if find[TEST_CARD]

    method = nodes.find { |n| n.attributes['text'] =~ TEST_METHOD }
    return [:switch, method] if method

    [:refuse, "the sheet's payment method isn't a test card: #{texts.join(' | ')}"]
  end
end
