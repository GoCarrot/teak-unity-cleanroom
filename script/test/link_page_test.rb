# frozen_string_literal: true

# ruby script/test/link_page_test.rb
require 'minitest/autorun'
require 'socket'
require 'tmpdir'
require_relative '../lib/link_page'

class LinkPageTest < Minitest::Test
  def setup
    @dir = Dir.mktmpdir
    @log = File.join(@dir, 'server.log')
    @port = free_port
  end

  def teardown
    LinkPage.stop(@waiter) if @waiter
    @holder&.close
    FileUtils.rm_rf(@dir)
  end

  def free_port
    server = TCPServer.new('127.0.0.1', 0)
    server.addr[1]
  ensure
    server&.close
  end

  def test_serves_this_checkouts_page
    @waiter = LinkPage.serve(port: @port, bind: '127.0.0.1', log_path: @log)
    refute_nil @waiter
    assert LinkPage.serves_page?(@port)
  end

  # Answers every request on 127.0.0.1:@port with body, as a server already on the port would.
  def hold_port(body)
    @holder = TCPServer.new('127.0.0.1', @port)
    Thread.new do
      loop do
        client = @holder.accept
        client.gets("\r\n\r\n")
        client.write("HTTP/1.1 200 OK\r\nContent-Length: #{body.bytesize}\r\nConnection: close\r\n\r\n#{body}")
        client.close
      end
    rescue IOError
      nil
    end
  end

  # What a second android-suite on the same port meets: the first one's server answers with the same
  # page, while this webrick fails to bind and exits.
  def test_a_server_already_on_the_port_isnt_taken_for_ours
    hold_port(File.binread(File.join(LinkPage::DIR, LinkPage::PAGE)))
    assert LinkPage.serves_page?(@port), 'the holder should answer with the page'

    assert_nil LinkPage.serve(port: @port, bind: '127.0.0.1', log_path: @log, wait: 5)
  end

  # ios-suite binds every address, which can succeed beside a server holding 127.0.0.1 alone; that one
  # then answers on 127.0.0.1, and its page isn't this checkout's.
  def test_a_started_server_that_isnt_answering_isnt_taken_for_ours
    hold_port('another page')

    assert_nil LinkPage.serve(port: @port, bind: '0.0.0.0', log_path: @log, wait: 5)
    assert LinkPage.started?(@log), 'webrick should have started beside the holder'
  end
end
