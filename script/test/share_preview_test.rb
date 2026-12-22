# frozen_string_literal: true

# ruby script/test/share_preview_test.rb
require 'minitest/autorun'
require_relative '../lib/share_preview'

class SharePreviewTest < Minitest::Test
  def test_accepts_a_shortlink
    assert_nil SharePreview.url_problem('https://teak-dev.freechips.link/c204968324')
  end

  # The driver types the URL into message fields, where a newline sends it.
  def test_rejects_whatever_could_send_or_split_the_message
    ["https://a.example/x\n", "https://a.example/x\nhello", 'https://a.example/x y', "https://a.example/\t"].each do |url|
      assert_match(/space or a newline/, SharePreview.url_problem(url), url.inspect)
    end
  end

  # A preview before the post would make Meta fetch the URL, and the post wouldn't be its first share.
  def test_post_runs_before_every_preview
    assert_equal SharePreview::POST, SharePreview.steps(post: true).first
    assert_equal SharePreview::PREVIEWS, SharePreview.steps(post: true).drop(1)
    assert_equal SharePreview::PREVIEWS, SharePreview.steps
  end

  # A failed post may already have fetched the URL, so a preview after it would spoil the first share.
  def test_a_failed_post_stops_the_run_before_any_preview
    ran = []
    results = SharePreview.run(SharePreview.steps(post: true)) do |name, _test|
      ran << name
      [name, name == 'facebook-post' ? 'timed out after 900s' : nil, "#{name}.png"]
    end
    assert_equal %w[facebook-post], ran
    assert_equal %w[facebook-post], results.map(&:first)
  end

  def test_a_passed_post_runs_every_preview
    ran = []
    results = SharePreview.run(SharePreview.steps(post: true)) do |name, _test|
      ran << name
      [name, nil, "#{name}.png"]
    end
    assert_equal %w[facebook-post instagram messenger facebook imessage], ran
    assert_equal ran, results.map(&:first)
  end

  def test_desktop_steps_post_first_and_skip_messages
    names = SharePreview.steps(desktop: true, post: true).map(&:first)
    assert_equal 'facebook-post', names.first
    refute_includes names, 'imessage'
  end

  def test_desktop_previews_instagram_then_facebook
    assert_equal %w[instagram facebook], SharePreview.steps(desktop: true).map(&:first)
  end

  def test_rejects_what_is_not_a_web_url
    [nil, '', 'teak613659812345256:///store', 'a.example/x', 'https://'].each do |url|
      refute_nil SharePreview.url_problem(url), url.inspect
    end
  end
end
