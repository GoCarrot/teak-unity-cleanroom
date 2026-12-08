# frozen_string_literal: true

# The device-run rows, shared by script/safari-links (iOS) and script/android-suite (Android). The
# app does one action per launch (Assets/TestDriver.DeviceRun.cs); this times the kill or the network
# cut around it, reads the player's profile, and judges the row from Teak's log lines.
#
# A device passed to DeviceRows.run provides:
#   launch(spec)          start a fresh process with the action
#   kill                  kill the app
#   offline(seconds) { }  cut the network, run the block, restore it. A device that can't take a
#                         signal while offline restores it after `seconds` instead.
#   offline_lead          seconds the app should wait after identify so the cut lands first
#   mark / events(mark)   DeviceRows::Event list logged since a mark
#   active?(mark)         whether the app launched since the mark is the one in front
#   settings_page { }     iOS only: start watching Settings, run the block once watching, and return
#                         [whether it came up on the app's page, the driver's lines]

require 'json'
require 'net/http'
require 'uri'

module DeviceRows
  Event = Struct.new(:at, :name, :endpoint, :id, :line, keyword_init: true)

  APP_ID = '613659812345256'
  ATTRIBUTE = 'automated_test_number'
  # Inside the 10s profile batch timer, so only a send made at backgrounding can land the value.
  KILL_AFTER = 4
  BATCH_SECONDS = 10
  # Carrot's settings give /me/profile this retry ladder.
  SERVER_LADDER = [2, 10, 30].freeze
  # Teak's own, for an endpoint the server gives none: one retry.
  DEFAULT_LADDER = [2].freeze
  # The ladder's jitter, plus room for timer and log latency.
  RUNG_TOLERANCE = 2.5

  ROWS = {
    1 => { actions: %w[set-background], kind: :background },
    # Unity's pause handler runs just before Teak ends the session on iOS, and did-enter-background
    # just after, so row 2 sets on both sides. Android's pause handler already runs after.
    2 => { actions: %w[set-on-pause set-in-background], kind: :background },
    3 => { actions: %w[set-on-pause], kind: :background },
    4 => { actions: %w[set], kind: :retry, endpoint: '/me/profile', ladder: SERVER_LADDER },
    5 => { actions: %w[set], kind: :retry, endpoint: '/me/profile', ladder: SERVER_LADDER },
    6 => { actions: %w[opt-out], kind: :retry, endpoint: '/me/channel_state.json', ladder: DEFAULT_LADDER },
    7 => { actions: %w[set-busy], kind: :background },
    8 => { actions: %w[open-settings], kind: :settings }
  }.freeze

  # The app's own "[Device Run] ..." lines, the same on both platforms.
  def self.app_event(line, at)
    text = line[/\[Device Run\] .*/] or return nil
    name = case text
           when /\] action / then 'run.action'
           when /\] identified/ then 'run.identified'
           when /\] set #{ATTRIBUTE}=/o then 'run.set'
           when /\] set platform push/ then 'run.push'
           else 'run.other'
           end
    Event.new(at: at, name: name, line: text)
  end

  def self.wait_for(device, mark, seconds)
    deadline = Time.now + seconds
    loop do
      found = device.events(mark).find { |e| yield e }
      return found if found || Time.now > deadline

      sleep 0.25
    end
  end

  def self.profile_number(user)
    reply = Net::HTTP.post_form(URI("https://gocarrot.com/games/#{APP_ID}/users.json"),
                                'do_not_track_event' => 'true', 'api_key' => user)
    JSON.parse(reply.body).dig('user_profile', 'number_attributes', ATTRIBUTE)
  end

  def self.user_of(action_event)
    action_event.line[/ user (.+)$/, 1].strip
  end

  COVERED = 'not run: the app never became active, something on the device is covering it'

  # Whether a profile-flush background task was open from the send to its reply. nil where the
  # device doesn't log tasks.
  def self.flush_task_held(events, send, reply)
    return nil unless events.any? { |e| e.name == 'task' }
    return false unless send && reply

    events.select { |e| e.name == 'task' && e.line.include?('begin io.teak.sdk.profileFlush') }.any? do |held|
      id = held.line[/id=\d+/]
      ended = events.find { |e| e.name == 'task' && e.at >= held.at && e.line.end_with?("end #{id}") }
      held.at <= send.at && (ended.nil? || ended.at >= reply.at)
    end
  end

  def self.background(device, action_name)
    value = rand(100_000..999_999)
    mark = device.mark
    device.launch("#{action_name}:#{value}:3")
    action = wait_for(device, mark, 90) { |e| e.name == 'run.action' }
    identified = action && wait_for(device, mark, 60) { |e| e.name == 'run.identified' }
    # An app that never became active has nothing to resign, so it would read as a lost value.
    return { passed: false, why: COVERED, evidence: tail(device, mark) } if identified && !device.active?(mark)

    set = identified && wait_for(device, mark, 60) { |e| e.name == 'run.set' && e.line.end_with?("=#{value}") }
    return { passed: false, why: 'not run: the app never set the value', value: value, evidence: tail(device, mark) } unless set

    seen = Time.now
    sleep KILL_AFTER
    device.kill
    killed_after = (Time.now - seen).round(1)
    sleep 3
    read = profile_number(user_of(action))

    events = device.events(mark)
    send = events.find { |e| e.name == 'request.send' && e.endpoint == '/me/profile' && e.line.include?(value.to_s) }
    reply = send && events.find { |e| e.name == 'request.reply' && e.id == send.id }
    passed = !read.nil? && read.to_f == value
    why = if passed then nil
          elsif !send then 'never sent at backgrounding'
          elsif !reply then 'sent, killed before the reply'
          else "replied, but the profile reads #{read.inspect}"
          end
    { passed: passed, why: why, value: value, profile: read, killed_after: killed_after,
      flush_task_held: flush_task_held(events, send, reply),
      evidence: events.select { |e| %w[run.set session.state task].include?(e.name) || (send && e.id == send.id) }.map(&:line) }
  end

  # :restore brings the network back before the ladder runs out, :exhaust after it has. For :restore,
  # Android does that about 5s after the first retry; iOS when the driver's fixed window ends,
  # wherever in the ladder that falls.
  def self.retry_ladder(device, row, mode)
    value = rand(100_000..999_999)
    mark = device.mark
    lead = device.offline_lead
    device.launch("#{row[:actions].first}:#{value}:#{lead}")
    action = wait_for(device, mark, 90) { |e| e.name == 'run.action' }
    identified = action && wait_for(device, mark, 60) { |e| e.name == 'run.identified' }
    return { passed: false, why: 'not run: the app never identified', evidence: tail(device, mark) } unless identified
    return { passed: false, why: COVERED, evidence: tail(device, mark) } unless device.active?(mark)

    first = nil
    device.offline(lead + BATCH_SECONDS + (mode == :restore ? 5 : 60)) do
      wait_for(device, mark, lead + 60) { |e| e.name == 'run.set' || e.name == 'run.push' }
      first = wait_for(device, mark, 40) { |e| e.name == 'request.send' && e.endpoint == row[:endpoint] }
      next unless first

      if mode == :restore
        wait_for(device, mark, 60) { |e| e.name == 'request.retry' && e.id == first.id }
        sleep 5
      else
        wait_for(device, mark, 120) { |e| e.name == 'request.retry.exhausted' && e.id == first.id }
      end
    end
    return { passed: false, why: "no #{row[:endpoint]} request was sent", evidence: tail(device, mark) } unless first

    of_request = -> { device.events(mark).select { |e| e.id == first.id } }
    # A failed attempt logs a reply too, with its retry right behind it. A reply that is still the
    # last line a few seconds later is the one the SDK accepted.
    if mode == :restore
      deadline = Time.now + 90
      sleep 3 until of_request.call.last&.name == 'request.reply' || Time.now > deadline
    end
    sleep 3

    events = of_request.call
    sends = events.select { |e| e.name == 'request.send' }
    retries = events.select { |e| e.name == 'request.retry' }
    delays = retries.each_with_index.filter_map { |r, i| sends[i + 1] && (sends[i + 1].at - r.at).round(2) }
    exhausted = events.any? { |e| e.name == 'request.retry.exhausted' }
    landed = events.last&.name == 'request.reply'
    # Nothing resends an exhausted request, so only the restore trial has a value to read back.
    read = mode == :restore && row[:endpoint] == '/me/profile' ? profile_number(user_of(action)) : nil

    problems = []
    problems << 'no request.retry line' if retries.empty?
    problems << "#{sends.size} sends for #{retries.size} retries" unless sends.size == retries.size + 1
    ladder = row[:ladder]
    delays.first(ladder.size).each_with_index do |d, i|
      problems << "rung #{i + 1} was #{d}s, wanted #{ladder[i]}s" if (d - ladder[i]).abs > RUNG_TOLERANCE
    end
    # The network can come back before the ladder runs out, so only the exhaust trial has to use it all.
    problems << "#{retries.size} retries, wanted #{ladder.size}" if retries.size > ladder.size || (mode == :exhaust && retries.size < ladder.size)
    if mode == :restore
      problems << 'no accepted reply after the network came back' unless landed
      problems << "profile reads #{read.inspect}, set #{value}" if row[:endpoint] == '/me/profile' && read.to_f != value
    else
      problems << 'no request.retry.exhausted' unless exhausted
    end
    { passed: problems.empty?, why: problems.empty? ? nil : problems.join('; '), value: value, profile: read,
      delays: delays, evidence: events.map { |e| "#{e.at.strftime('%H:%M:%S.%L')} #{e.line}" } }
  end

  def self.settings_link(device)
    return { passed: false, why: 'not run: iOS only' } unless device.respond_to?(:settings_page)

    mark = device.mark
    identified = nil
    covered = false
    shown, driver_lines = device.settings_page do
      device.launch('open-settings:0:5')
      identified = wait_for(device, mark, 90) { |e| e.name == 'run.identified' }
      covered = identified && !device.active?(mark)
    end
    evidence = tail(device, mark) + driver_lines
    return { passed: false, why: 'not run: the app never identified', evidence: evidence } unless identified
    return { passed: false, why: COVERED, evidence: evidence } if covered

    { passed: shown, why: shown ? nil : "Settings didn't come up on the app's page", evidence: evidence }
  end

  def self.tail(device, mark)
    device.events(mark).last(20).map(&:line)
  end

  # The opt-out row leaves the player opted out, which later notification tests on the device would
  # trip on.
  def self.restore_push(device)
    mark = device.mark
    device.launch('opt-in:0:3')
    reply = wait_for(device, mark, 90) { |e| e.line.include?('platform push reply') }
    puts "[rows] #{reply ? reply.line.sub('[Device Run] ', '') : 'platform push NOT restored, opt the test player back in'}"
  end

  # Runs the rows, prints each trial, writes results.json. True when every trial passed.
  def self.run(device, rows:, trials:, out_dir:, meta:)
    results = []
    rows.each do |number|
      row = ROWS.fetch(number)
      runs = case row[:kind]
             when :background then row[:actions].product((1..trials).to_a).map { |action, i| ["#{action} #{i}", action] }
             # A single retry fires too soon to bring the network back for it.
             when :retry then (row[:ladder].size > 1 ? %i[restore exhaust] : %i[exhaust]).map { |mode| [mode.to_s, mode] }
             else [[row[:actions].first, nil]]
             end
      runs.each do |name, arg|
        result = case row[:kind]
                 when :background then background(device, arg)
                 when :retry then retry_ladder(device, row, arg)
                 else settings_link(device)
                 end
        results << { row: number, trial: name, at: Time.now.strftime('%Y-%m-%d %H:%M:%S %z'), **result }
        extra = [("delays #{result[:delays]}" if result[:delays]), ("profile #{result[:profile]}" if result[:profile]),
                 ("flush task held: #{result[:flush_task_held]}" unless result[:flush_task_held].nil?)].compact.join(', ')
        puts "[rows] row #{number} #{name}: #{result[:passed] ? 'Passed' : "Failed (#{result[:why]})"} #{extra}"
        $stdout.flush
        File.write(File.join(out_dir, 'results.json'), JSON.pretty_generate(meta.merge(results: results)))
      end
      restore_push(device) if row[:actions].include?('opt-out')
    end
    puts "[rows] #{results.count { |r| r[:passed] }}/#{results.size} passed, results in #{File.join(out_dir, 'results.json')}"
    results.all? { |r| r[:passed] }
  end
end
