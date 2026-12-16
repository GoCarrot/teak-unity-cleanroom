# frozen_string_literal: true

require 'fileutils'
require 'json'
require 'open3'
require 'tmpdir'

# The XCUITest driver in ios-driver/ as the host scripts use it: building it, and keeping the
# screenshots its tests attach.
module UiDriver
  ROOT = File.expand_path('../..', __dir__)
  PROJECT = File.join(ROOT, 'ios-driver', 'CleanroomDriver.xcodeproj')
  DERIVED_DATA = File.join(ROOT, 'build', 'DriverDerivedData')

  # Builds the driver for destination (an xcodebuild -destination value), with the build's output in
  # out_dir/driver-build.log. Aborts when it fails.
  def self.build(destination, out_dir, extra = [])
    out, status = Open3.capture2e('xcodebuild', 'build-for-testing', '-project', PROJECT, '-scheme', 'Driver',
                                  '-destination', destination, '-derivedDataPath', DERIVED_DATA, *extra)
    log = File.join(out_dir, 'driver-build.log')
    File.write(log, out)
    abort "driver build failed, see #{log}" unless status.success?
  end

  # The newest .xctestrun a build left, or nil. pattern narrows it to one platform's.
  def self.xctestrun(pattern = '*.xctestrun')
    Dir.glob(File.join(DERIVED_DATA, 'Build', 'Products', pattern)).max_by { |f| File.mtime(f) }
  end

  # Copies the screenshots out of a result bundle into dir, so they outlive it.
  def self.keep_screenshots(bundle, dir)
    return unless File.directory?(bundle)

    Dir.mktmpdir('attachments') do |tmp|
      _, status = Open3.capture2e('xcrun', 'xcresulttool', 'export', 'attachments', '--path', bundle, '--output-path', tmp)
      next unless status.success? && File.exist?(File.join(tmp, 'manifest.json'))

      JSON.parse(File.read(File.join(tmp, 'manifest.json'))).flat_map { |test| test['attachments'] || [] }.each do |a|
        next unless a['exportedFileName'].to_s.end_with?('.png')

        FileUtils.mkdir_p(dir)
        name = a['suggestedHumanReadableName'].to_s.sub(/_\d+_[0-9A-F-]+\.png\z/, '.png')
        FileUtils.cp(File.join(tmp, a['exportedFileName']), File.join(dir, name))
      end
    end
  end
end
