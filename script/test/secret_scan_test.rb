# frozen_string_literal: true

# ruby script/test/secret_scan_test.rb
require 'minitest/autorun'
require 'open3'
require 'tmpdir'
require_relative '../lib/secret_scan'

class SecretScanTest < Minitest::Test
  SECRET = 'correct-horse-battery-staple'

  def setup
    @dir = Dir.mktmpdir
    @since = Time.now - 60
  end

  def teardown
    FileUtils.chmod_R(0o700, @dir)
    FileUtils.rm_rf(@dir)
  end

  def write(name, bytes)
    File.join(@dir, name).tap { |path| File.binwrite(path, bytes) }
  end

  # Enough text around the secret that the tool entropy-codes it, as Xcode's data is: a short input
  # can be stored as is, and then a plain search finds it anyway.
  def compressed(tool, text)
    body = (1..300).map { |i| "activity #{i} Tap \"Button #{i * 7}\"\n" }.insert(150, "Type '#{text}'\n").join
    out, status = Open3.capture2(tool, '-c', stdin_data: body, binmode: true)
    assert status.success?, "#{tool} failed"
    refute_includes out, text, "#{tool} left the text readable as is"
    out
  end

  def hits(secret = SECRET) = SecretScan.scan(secret, [@dir], since: @since).hits.map { |p| File.basename(p) }

  def test_finds_the_secret_plain_zstd_gzip_and_utf16
    write('plain', "x #{SECRET} y")
    write('zstd', compressed('zstd', SECRET))
    write('gzip', compressed('gzip', SECRET))
    write('utf16', SECRET.encode('UTF-16LE'))
    write('none', 'nothing here')
    assert_equal %w[gzip plain utf16 zstd], hits.sort
  end

  def test_finds_a_cut_off_copy
    write('title', "Type '#{SECRET[0, 20]}...' into SecureTextField")
    assert_equal ['title'], hits
  end

  def test_skips_files_older_than_since
    File.utime(@since - 10, @since - 10, write('old', SECRET))
    assert_empty hits
  end

  def test_passes_over_a_directory_it_cannot_list
    locked = File.join(@dir, 'locked')
    Dir.mkdir(locked)
    File.binwrite(File.join(locked, 'inside'), SECRET)
    File.chmod(0o000, locked)
    write('plain', SECRET)
    assert_equal ['plain'], hits
  end

  # A file the scan can't read can't be shown clean, so it counts against the check like a hit.
  def test_a_file_too_big_to_read_is_not_cleared
    write('big', 'x' * 64)
    write('small', 'nothing here')
    result = SecretScan.scan(SECRET, [@dir], since: @since, max_bytes: 32)
    assert_equal %w[big], result.unread.map { |p| File.basename(p) }
    assert_equal %w[big], result.uncleared.map { |p| File.basename(p) }
  end
end
