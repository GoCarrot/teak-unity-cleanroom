# frozen_string_literal: true

require 'net/http'

# The page of links the suites tap, safari-links/suite.html, served from this Mac for script/ios-suite
# and script/android-suite.
module LinkPage
  DIR = File.expand_path('../../safari-links', __dir__)
  PAGE = 'suite.html'
  # webrick logs this once it holds the port. One that can't bind exits without it.
  STARTED = 'WEBrick::HTTPServer#start'

  module_function

  # webrick isn't in the Gemfile, so the server runs outside any bundle the runner was started in.
  def unbundled(&block)
    defined?(Bundler) ? Bundler.with_unbundled_env(&block) : yield
  end

  def webrick?
    unbundled { system('ruby', '-e', 'require "webrick"', out: File::NULL, err: File::NULL) }
  end

  # Serves DIR on port, bound to bind, with its log at log_path. A waiter for the server (for stop),
  # or nil, with the server stopped, unless it started and serves this checkout's page on 127.0.0.1.
  # Something else already on the port answers too, before webrick has failed to bind, so answering
  # proves nothing: it's webrick's own start line, and then the page's bytes, that are checked.
  def serve(port:, bind:, log_path:, wait: 10)
    pid = unbundled do
      Process.spawn('ruby', '-run', '-e', 'httpd', DIR, '-p', port.to_s, '-b', bind,
                    out: log_path, err: log_path, pgroup: true)
    end
    waiter = Process.detach(pid)
    deadline = Time.now + wait
    sleep 0.2 until started?(log_path) || !waiter.alive? || Time.now >= deadline
    return stop(waiter) unless waiter.alive? && started?(log_path) && serves_page?(port)

    waiter
  end

  def started?(log_path)
    File.exist?(log_path) && File.read(log_path).include?(STARTED)
  end

  def serves_page?(port)
    Net::HTTP.start('127.0.0.1', port, open_timeout: 5, read_timeout: 5) do |http|
      http.get("/#{PAGE}").body == File.binread(File.join(DIR, PAGE))
    end
  rescue SystemCallError, IOError, Timeout::Error
    false
  end

  # Stops the server; nil, for serve.
  def stop(waiter)
    Process.kill('TERM', -waiter.pid) if waiter.alive?
    waiter.join(5)
    nil
  rescue SystemCallError # already gone
    nil
  end
end
