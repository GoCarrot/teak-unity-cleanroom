# frozen_string_literal: true

# TestDriver's log lines, shared by script/ios-suite and script/android-suite.

# One test in run order. Names can repeat ("Delete Email" runs twice), so lines match by position.
# note says why, when the runner knows more than the app's result does.
Entry = Struct.new(:name, :status, :note, keyword_init: true)

# Reads TestDriver's log lines into per-test results.
class SuiteLog
  attr_reader :entries, :current, :restart_error

  # withheld maps a runner action the runner chose not to offer to why. A test the app skips for one
  # of those is Not run, with the why as its note, rather than Skipped.
  def initialize(withheld: {})
    @withheld = withheld
    @entries = []
    @failed_by_runner = {}
    @announced = nil
    @current = nil
    @before_resume = nil
    @resume_error = nil
    @complete = false
  end

  def complete?
    @complete
  end

  # True once the first test has begun, which is after the whole test list was logged.
  def started?
    @entries.any? { |e| !e.status.nil? }
  end

  def feed(line)
    # After a restart the app's lines describe a second run, not this one.
    return if @restart_error

    case line
    # A second list once tests have run means the app started the suite over. Taking it would drop the
    # results so far, so it's kept as an error instead.
    when /\[Test Driver\] tests: (\d+)/
      if started?
        @restart_error ||= 'The app started the suite over instead of resuming, so the results so far would be lost.'
        return
      end
      @announced = Regexp.last_match(1).to_i
      @entries = []
      @current = nil
    # The app logs its list again on every resume. After an upgrade it's another build's list, which
    # can have tests the first build didn't (SK2 is only in IAP 5 builds). The results so far carry
    # over when "resumed" arrives.
    when /\[Test Driver\] tests after resume: (\d+)/
      @before_resume = @entries
      @announced = Regexp.last_match(1).to_i
      @entries = []
      @current = nil
    when /\[Test Driver\] test (.+)$/
      @entries << Entry.new(name: Regexp.last_match(1).strip, status: nil)
    when /\[Test Driver\] begin (.+)$/
      name = Regexp.last_match(1).strip
      @current = @entries.find { |e| e.name == name && e.status.nil? }
      @current.status = 'Running' if @current
    # After a kill the app comes back in the test that asked for it, not at the top of the list.
    when /\[Test Driver\] resumed (.+)$/
      name = Regexp.last_match(1).strip
      carry_over(name) if @before_resume
      @current = @entries.find { |e| e.name == name && e.status == 'Running' }
    # Skipped counts as not passed: a test the runner couldn't drive didn't show anything.
    when /\[Test Driver\] result (.+): (Passed|Failed|Skipped)/
      name = Regexp.last_match(1).strip
      entry = @entries.find { |e| e.name == name && (e.status.nil? || e.status == 'Running') }
      if entry
        entry.status = @failed_by_runner.key?(entry.object_id) ? 'Failed' : Regexp.last_match(2)
        action = line[/Skipped \(the runner can't (\S+)\)/, 1]
        if entry.status == 'Skipped' && @withheld.key?(action)
          entry.status = 'Not run'
          entry.note = "not run: #{@withheld[action]}"
        end
      end
      @current = nil if entry.equal?(@current)
    when /\[Test Driver\] (can't resume .*)$/
      @restart_error ||= "The app #{Regexp.last_match(1)}."
    when /\[Test Driver\] suite complete/
      @complete = true
    end
  end

  # [action, args, requested_at] for a "[Test Driver] runner <action> [args] at=<epoch ms>" line, or nil.
  # The app's time comes off the end first, so it never reads as an action's args.
  def self.runner_request(line)
    request = line[/\[Test Driver\] runner (.+)$/, 1]
    return nil unless request

    at = request.slice!(/ at=(\d+)\z/) && Regexp.last_match(1)
    action, args = request.split(' ', 2)
    [action, args, at && Time.at(at.to_i / 1000.0)]
  end

  # When to kill for "kill-relaunch <delay>": [seconds to sleep first, nil, nil] or, when the line was
  # read too late, [0, seconds late, why the test fails]. The delay counts from the app's time on the line, and only what's
  # left is waited out. A kill that can't land within a second of the delay may have let a send through
  # that the test means to cut off. Never longer than the delay: a device clock ahead of this Mac's
  # would otherwise push the kill late.
  def self.kill_wait(args, requested_at, now = Time.now)
    delay = args.to_f
    late = requested_at ? now - requested_at : 0
    if delay.positive? && late > delay + 1
      [0, late, format('the kill landed %.1fs after the request, wanted %gs', late, delay)]
    else
      [[[delay - late, delay].min, 0].max, nil, nil]
    end
  end

  # Fails the test that's running, whatever the app reports for it: the runner saw it go wrong.
  def fail_current(note)
    return unless @current

    @failed_by_runner[@current.object_id] = true
    @current.note = note
  end

  # What's wrong with the test list, or nil. A name line lost or split by other output leaves its
  # test off the list, where a failure wouldn't show.
  def list_error
    return @resume_error if @resume_error
    return if @announced == @entries.size

    count = @announced ? "announced #{@announced}" : 'logged no count'
    "Read #{@entries.size} test names, but the app #{count}. Run it again."
  end

  # Copies the results so far onto the list logged on resume, by position. Both lists have to be the
  # same up to the resumed test, or a result could land on the wrong test.
  def carry_over(resumed)
    before = @before_resume
    @before_resume = nil
    at = before.index { |e| e.name == resumed && e.status == 'Running' }
    same = at && @entries.size > at && (0..at).all? { |i| before[i].name == @entries[i].name }
    unless same
      @resume_error = "The test list the app logged on resume differs from the first one before \"#{resumed}\"."
      return
    end
    # The earlier entries themselves, not copies of their fields, so nothing set on one (a note, the
    # runner having failed it) is lost.
    (0..at).each { |i| @entries[i] = before[i] }
  end

  # Marks every test without a result Not run, then prints the table.
  def print_results(heading)
    @entries.each { |e| e.status = 'Not run' if e.status.nil? || e.status == 'Running' }
    puts
    puts "Results (#{heading})"
    puts '-' * 72
    @entries.each_with_index do |e, i|
      puts format('%3d  %-10s %s', i + 1, e.status, e.name) + (e.note ? " (#{e.note})" : '')
    end
    puts '-' * 72
    puts @entries.group_by(&:status).transform_values(&:size).map { |k, v| "#{k}: #{v}" }.join(', ')
    puts
  end

  # Marks the test that was running (or, if none, the next one) and leaves the rest Not run.
  def interrupt(status)
    target = @current || @entries.find { |e| e.status.nil? }
    target.status = status if target
    target
  end
end
