# frozen_string_literal: true

# Which app process the suite is running in, for script/android-suite.
#
# A [Test Driver] line from a new process means the app died and came back, which starts the suite
# over, unless the runner killed it for a test (a handoff): then the first new process to log is where
# the suite carries on, and the old one's late lines are dropped.
class SuitePid
  attr_reader :pid

  def initialize
    @lock = Mutex.new
    @pid = nil
    @retired = []
    @handoff = false
    @relaunched = false
  end

  # :feed for a line from the suite's process, :drop for a late line from one the runner killed, or
  # :relaunched once a process nobody asked for has logged. After that every line is :relaunched.
  def line_from(pid)
    @lock.synchronize do
      return :relaunched if @relaunched
      @pid ||= pid
      return :feed if pid == @pid
      return :drop if @retired.include?(pid)

      if @handoff
        @retired << @pid
        @pid = pid
        @handoff = false
        :feed
      else
        @relaunched = true
        :relaunched
      end
    end
  end

  # The runner is about to kill the app; the next new process carries on the suite.
  def handoff!
    @lock.synchronize { @handoff = true }
  end

  # The kill didn't land, so the app carries on in the same process.
  def cancel_handoff!
    @lock.synchronize { @handoff = false }
  end

  def handoff?
    @lock.synchronize { @handoff }
  end

  def relaunched?
    @lock.synchronize { @relaunched }
  end
end
