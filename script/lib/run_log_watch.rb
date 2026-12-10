# frozen_string_literal: true

# Counts failed reads of the app's run log. The runner learns what the app asks for only from that log,
# so once reads that used to work keep failing, every request goes unanswered and each test waits out
# its own timeout. Failures before the first good read don't count: the app hasn't written the log yet.
class RunLogWatch
  LIMIT = 5

  attr_reader :misses

  def initialize(limit: LIMIT)
    @limit = limit
    @read_once = false
    @misses = 0
    @mutex = Mutex.new
  end

  def record(ok)
    @mutex.synchronize do
      if ok
        @read_once = true
        @misses = 0
      elsif @read_once
        @misses += 1
      end
    end
  end

  # True once LIMIT reads in a row have failed since the last good one.
  def blind?
    @mutex.synchronize { @misses >= @limit }
  end

  # Starts over as if nothing had been read: a new build installed over the app hasn't written its log
  # yet, and its copies fail until it does.
  def reset
    @mutex.synchronize do
      @read_once = false
      @misses = 0
    end
  end
end
