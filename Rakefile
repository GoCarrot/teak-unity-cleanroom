# frozen_string_literal: true

require 'awesome_print'
require 'rake/clean'
require 'shellwords'
require 'mustache'
require 'httparty'
require 'terminal-notifier'
require 'tmpdir'
require 'fileutils'
require 'open3'
require_relative 'script/lib/unity_editors'
require_relative 'script/lib/pod_install'
CLEAN.include '**/.DS_Store'

#
# Extend Rake to have current_task
#
require 'rake'
module Rake
  #
  # Extend Application
  #
  class Application
    attr_accessor :current_task
  end
  #
  # Extend Task
  #
  class Task
    alias old_execute execute
    def execute(args = nil)
      Rake.application.current_task = self
      old_execute(args)
    end
  end
end

desc 'Build Unity package'
task :default

UNITY_COMPILERS = %i[gmsc smcs smcs mcs csc].freeze
UNITY_EDITORS_DIR = UnityEditors::DIR
PROJECT_PATH = Rake.application.original_dir

def pinned_unity_version
  UnityEditors.pinned(PROJECT_PATH)
end

UNITY_HOME = ENV.fetch('UNITY_HOME') do
  version = pinned_unity_version
  version ? File.join(UNITY_EDITORS_DIR, version) : nil
end
# The sandbox account and password are for script/ios-suite alone. They come out of rake's environment
# as the Rakefile loads, before any task runs, because xcodebuild stores the environment it was started
# with in its build data, and rake starts the app's xcodebuild. test:ios hands them to ios-suite.
SANDBOX_ENV = %w[CLEANROOM_SANDBOX_ACCOUNT CLEANROOM_SANDBOX_PASSWORD].to_h { |key| [key, ENV.delete(key)] }.compact
RVM_VARS = %w[GEM_HOME IRBRC MY_RUBY_HOME GEM_PATH].freeze
BUILD_TYPE = ENV.fetch('BUILD_TYPE', 'dev')
IOS_LIFECYCLES = %w[scene legacy].freeze
IOS_LIFECYCLE = ENV.fetch('IOS_LIFECYCLE', 'scene')
IOS_SDKS = %w[device simulator].freeze
IOS_SDK = ENV.fetch('IOS_SDK', 'device')
abort "IOS_SDK must be one of #{IOS_SDKS.join(', ')} (got '#{IOS_SDK}')" unless IOS_SDKS.include?(IOS_SDK)
abort "IOS_LIFECYCLE must be one of #{IOS_LIFECYCLES.join(', ')} (got '#{IOS_LIFECYCLE}')" unless IOS_LIFECYCLES.include?(IOS_LIFECYCLE)
TARGET_API = ENV.fetch('TARGET_API', 36)
TEAK_CREDENTIALS = {
  'dev' => {
    package_name: 'io.teak.app.unity.dev',
    facebook_app_id: '613659812345256', # Test app 274159874171598
    facebook_client_token: '6a570e61cb8df8da11e55729f6b9163c',
    teak_app_id: '613659812345256',
    teak_api_key: '41ff00cfd4cb85702e265aa3d5ab7858',
    teak_gcm_sender_id: '271311759137',
    teak_firebase_project_id: 'teak-sdk-test-c3bf7',
    teak_firebase_app_id: '1:271311759137:android:f199517707f3ce862e4060',
    teak_firebase_api_key: 'AIzaSyAzBOa2X1aOWQaesIJGH0V_nY2AF36hfUg',
    teak_short_url_domain: 'teak-dev.freechips.link',
    signing_key: 'io.teak.app.unity.dev.upload.keystore',
    adm_key: 'eyJhbGciOiJSU0EtU0hBMjU2IiwidmVyIjoiMSJ9.eyJ2ZXIiOiIzIiwiZW5kcG9pbnRzIjp7ImF1dGh6IjoiaHR0cHM6Ly93d3cuYW1hem9uLmNvbS9hcC9vYSIsInRva2VuRXhjaGFuZ2UiOiJodHRwczovL2FwaS5hbWF6b24uY29tL2F1dGgvbzIvdG9rZW4ifSwiY2xpZW50SWQiOiJhbXpuMS5hcHBsaWNhdGlvbi1vYTItY2xpZW50LmJlM2Q1YzA0YWM3NTQyMTZhNjk0YWJmNzhkOGRhNTE0IiwiYXBwRmFtaWx5SWQiOiJhbXpuMS5hcHBsaWNhdGlvbi43OGUwMmEwZGM5ZGI0ZTRhODRiNmUyYTk5NWY3NDhmMCIsImlzcyI6IkFtYXpvbiIsInR5cGUiOiJBUElLZXkiLCJwa2ciOiJpby50ZWFrLmFwcC51bml0eS5kZXYiLCJhcHBWYXJpYW50SWQiOiJhbXpuMS5hcHBsaWNhdGlvbi1jbGllbnQuNjc3ODdmY2QwYjQ0NDE4MWE0MTMwN2M4YTlmNGFkOGEiLCJ0cnVzdFBvb2wiOm51bGwsImFwcHNpZ1NoYTI1NiI6IjNFOjc1OkU4Ojk1OkIyOjc0OjM5OkNGOjNFOkQ0OkIzOjJBOkM4OjhCOjE5OkEyOkEzOjM4OkZBOjEzOkYyOkIyOjQ4OjIwOjNBOjczOjNCOjE1OjkxOkVBOjMxOjYzIiwiYXBwc2lnIjoiMTk6QTY6MzQ6MUI6QkI6NDY6NTk6RkU6Nzk6MzE6QjI6QTE6QTY6Qjk6MDY6M0EiLCJhcHBJZCI6ImFtem4xLmFwcGxpY2F0aW9uLWNsaWVudC42Nzc4N2ZjZDBiNDQ0MTgxYTQxMzA3YzhhOWY0YWQ4YSIsImlkIjoiZTRjODRlMzktYzBiNi00YmRhLWFiMzAtYmI3NjVjMDk5ZDJiIiwiaWF0IjoiMTYwMDgwNTAyMjgzOCJ9.eBml9Nu6l6qfVRmeB9vz9ObwQ8/nhroi+D7nft+ZF2RycYFSFQVrX+W/bTucAwWlbBaitPh07kcnT65ZFV3F1EEq1np6B8hCqQ2HnIYKwnt8fu8MRzg4026Wrl1B449RuHjmQnBPGB5jTHfAkx1jyX8bU+70fSKi+X0AifQ1OZs/zden2URwbQWyY+PotLV6B2gI0p1SC9MtYqCthME5mF9ONj+WnrrLdomKpJ+vjxuD8buxha4ZS8dAuPfjvaUmHAEiXTqXt9i+61un4KPQCOh/0XFXrl94gnmaaR6CWiTe1jevthM5ibBx370gzA4uvBKJVpws17WBv7n0Mxqv7w=='
  },
  'prod' => {
    package_name: 'io.teak.app.unity.prod',
    facebook_app_id: '1136371193060244',
    facebook_client_token: '000249829bec9aaf3a26bba738a7efa5',
    teak_app_id: '1136371193060244',
    teak_api_key: '1f3850f794b9093864a0778009744d03',
    teak_gcm_sender_id: '684769573210',
    teak_firebase_project_id: 'demoproject-fa1cf',
    teak_firebase_app_id: '1:684769573210:android:052e0514ae70a27c37db63',
    teak_firebase_api_key: 'AIzaSyBa55e7eIJKA4kzwZjf3Gf_MrnH2lODiho',
    teak_short_url_domain: 'teak-prod.freechips.link',
    signing_key: 'io.teak.app.unity.prod.keystore',
    adm_key: 'eyJhbGciOiJSU0EtU0hBMjU2IiwidmVyIjoiMSJ9.eyJ2ZXIiOiIzIiwiZW5kcG9pbnRzIjp7ImF1dGh6IjoiaHR0cHM6Ly93d3cuYW1hem9uLmNvbS9hcC9vYSIsInRva2VuRXhjaGFuZ2UiOiJodHRwczovL2FwaS5hbWF6b24uY29tL2F1dGgvbzIvdG9rZW4ifSwiY2xpZW50SWQiOiJhbXpuMS5hcHBsaWNhdGlvbi1vYTItY2xpZW50LmE0NGU4Yzc5ODQ3ODQ3ODE4NzU1ZWU4YjliNDI2ZDgyIiwiYXBwRmFtaWx5SWQiOiJhbXpuMS5hcHBsaWNhdGlvbi43OGUwMmEwZGM5ZGI0ZTRhODRiNmUyYTk5NWY3NDhmMCIsImlzcyI6IkFtYXpvbiIsInR5cGUiOiJBUElLZXkiLCJwa2ciOiJpby50ZWFrLmFwcC51bml0eS5wcm9kIiwiYXBwVmFyaWFudElkIjoiYW16bjEuYXBwbGljYXRpb24tY2xpZW50LjJiMzA2ODM2Yjk3MzRmYjNhZTA0NzVhYWM0ZmFjZTVjIiwidHJ1c3RQb29sIjpudWxsLCJhcHBzaWdTaGEyNTYiOiJGQjoxMTo3NjowQToxRDo1Nzo3QjpBMjo4RDpGNjpERDo4NDpDODo2NzpGNzpFMTozRjpEQjo3NToyQjoyRTpCQzozNjo3NTo5QTo2Qjo5MDo3MDpDNjowQzo5QTpBOCIsImFwcHNpZyI6IjQ1OkI1OjVEOkM0OjI5OjNFOjREOjc5OjAwOkUwOjg0OjZGOjQ5OkRCOjZCOjgwIiwiYXBwSWQiOiJhbXpuMS5hcHBsaWNhdGlvbi1jbGllbnQuMmIzMDY4MzZiOTczNGZiM2FlMDQ3NWFhYzRmYWNlNWMiLCJpZCI6IjY4MjFhZWIyLWQ1Y2UtNDVjOS1hMDUyLTBhOWYwMGJkNTUyMCIsImlhdCI6IjE1OTg5MDc2MjUwMjUifQ==.G/ShmiPOBiKOKCoTVKdec+INUZIdOlZRB8CeZRzz4LVSMGJkzzkapZAl7/aQ8khk5PuQVpMbQqhcSEjYhhvBlXzkW0XlqJHKQ4viA30sF5e2wbo62UINL38/6TQKj7m1bre/JEfTupnWnxHHib6sL0T4iYRO7pteeg9PFKDanlC+CFBY29XWWzypE6cfrWY/rsXazCUF2Tw9vP96zfsQy6KZ/jsG3PvOUppMlhw9m7kWPZp+nKCso5UTrYYUxtrpTOnZSGZCKtXm2KmsFqAUQgSjakYZPzrnSroficz/vwDwJG6zlktKwDeD+j0+KM11bsOgnpLnAUOPfF5gZ+xcjg=='
  }
}.freeze
# Google Play Android builds are the Play app: package and Firebase client below. The dev Play app is
# io.teak.sdk.unity.dev because io.teak.app.unity.dev is held by a deleted Play account. A license
# tester can buy in a sideloaded, debug-signed build of it. It's also the package Teak SDK - Dev's
# shortlink domain verifies. iOS and Amazon keep TEAK_CREDENTIALS' package.
# PLAY_UPLOAD=true builds a release AAB Google Play accepts: not debuggable, versionCode from
# PLAY_VERSION_CODE.
PLAY_APP_CREDENTIALS = {
  'dev' => {
    package_name: 'io.teak.sdk.unity.dev',
    teak_firebase_app_id: '1:271311759137:android:7c8fd37820c5fab52e4060'
  }
}.freeze

# signing/debug.keystore's password: from the environment, else 1Password through `op`.
DEBUG_KEYSTORE_PASSWORD_ENV = 'CLEANROOM_KEYSTORE_PASSWORD'
DEBUG_KEYSTORE_PASSWORD_REF = 'op://Teakie Claude/Cleanroom Debug Keystore/password'

def debug_keystore_password
  return ENV[DEBUG_KEYSTORE_PASSWORD_ENV] unless ENV[DEBUG_KEYSTORE_PASSWORD_ENV].to_s.empty?

  password, status = Open3.capture2('op', 'read', DEBUG_KEYSTORE_PASSWORD_REF, err: File::NULL)
  return password.chomp if status.success? && !password.chomp.empty?

  abort "signing/debug.keystore needs its password: set #{DEBUG_KEYSTORE_PASSWORD_ENV}, or sign in to `op` " \
        "with access to #{DEBUG_KEYSTORE_PASSWORD_REF}"
rescue Errno::ENOENT # op isn't installed
  abort "signing/debug.keystore needs its password: set #{DEBUG_KEYSTORE_PASSWORD_ENV}"
end

def play_upload?
  ENV.fetch('PLAY_UPLOAD', false).to_s == 'true'
end

def refuse_play_upload(store)
  abort "PLAY_UPLOAD is Google Play only, not #{store}" if play_upload?
end

# Checked up front so a bad value fails before Unity runs.
abort 'PLAY_UPLOAD needs an integer PLAY_VERSION_CODE (above the last Play upload)' if play_upload? && ENV.fetch('PLAY_VERSION_CODE', '') !~ /\A\d+\z/
abort "PLAY_UPLOAD has no Play app for BUILD_TYPE=#{BUILD_TYPE}" if play_upload? && !PLAY_APP_CREDENTIALS.key?(BUILD_TYPE)

def credentials
  TEAK_CREDENTIALS[BUILD_TYPE]
end

def android_credentials(amazon: false)
  amazon ? credentials : credentials.merge(PLAY_APP_CREDENTIALS.fetch(BUILD_TYPE, {}))
end

PACKAGE_NAME = credentials[:package_name]
ANDROID_PACKAGE_NAME = android_credentials[:package_name]
SIGNING_KEY = TEAK_CREDENTIALS[BUILD_TYPE][:signing_key]

def kms_key
  @kms_key ||= `aws kms decrypt --ciphertext-blob fileb://kms/store_encryption_key.key --output text --query Plaintext | base64 --decode`.freeze
end

def fb_upload_token
  ENV.fetch('FB_UPLOAD_TOKEN') { `openssl enc -md MD5 -d -aes-256-cbc -in kms/encrypted_fb_upload_token.data -k #{kms_key}` }
end

FORCE_CIRCLE_BUILD_ON_FETCH = ENV.fetch('FORCE_CIRCLE_BUILD_ON_FETCH', false)

def unity?
  !UNITY_HOME.nil? && File.exist?("#{UNITY_HOME}/Unity.app/Contents/MacOS/Unity")
end

# Aborts before any Unity launch if the editor we would use isn't installed.
def require_unity!
  return if unity?

  installed = UnityEditors.installed
  if UNITY_HOME.nil?
    abort "Can't read m_EditorVersion from ProjectSettings/ProjectVersion.txt in #{PROJECT_PATH}. " \
          "Set UNITY_HOME to an installed editor (installed: #{installed.join(', ')})."
  end
  pin = ENV.key?('UNITY_HOME') ? '' : " ProjectVersion.txt pins #{pinned_unity_version}."
  abort "Unity editor not found at #{UNITY_HOME}.#{pin} Installed: #{installed.join(', ')}."
end

def ci?
  ENV.fetch('CI', false).to_s == 'true'
end

def purchasing_plugin
  if ENV.fetch('USE_PRIME31', false).to_s == 'true'
    :prime_31
  elsif ENV.fetch('USE_UNITY_IAP', true).to_s == 'true'
    :unity_purchasing
  else
    nil
  end
end

def use_prime31?
  purchasing_plugin == :prime_31
end

def use_unity_iap?
  purchasing_plugin == :unity_purchasing
end

def android_il2cpp?
  # Default to IL2CPP so the cleanroom ships a 64-bit (arm64-v8a) APK matching how
  # production games build. Set USE_IL2CPP_ON_ANDROID=false for a Mono/armeabi-v7a build.
  ENV.fetch('USE_IL2CPP_ON_ANDROID', true).to_s == 'true'
end

# A minified build is a release one (R8 only runs on release here). The manifest stays debuggable, so
# Teak still writes the log lines the runners read.
def android_minify?
  ENV.fetch('ANDROID_MINIFY', false).to_s == 'true'
end

# MANAGED_STRIPPING=high (or low, medium) overrides the stripping level for one Android or iOS build.
def stripping_args
  ENV['MANAGED_STRIPPING'] ? ['--stripping', ENV['MANAGED_STRIPPING']] : []
end

def prod?
  BUILD_TYPE.to_s == 'prod'
end

def unity_version
  if UNITY_HOME.include? '2018'
    2018
  elsif UNITY_HOME.include? '2019'
    2019
  elsif UNITY_HOME.include? '2020'
    2020
  end
end

def using_unitypackage?
  File.file?(File.join(PROJECT_PATH, 'Teak.unitypackage'))
end

def use_facebook?
  ENV.fetch('USE_FACEBOOK', false).to_s == 'true'
end

AMAZON_APPSTORE_SDK_VERSION = '3.0.9'

def use_appstore_sdk?
  ENV.fetch('USE_APPSTORE_SDK', false).to_s == 'true'
end

# Unity IAP store the next unity() call renders the manifest and UNITY_PURCHASING_V5 for.
# Google Play needs billing 8+, so it gets IAP 5. iOS, WebGL and Amazon without the Appstore SDK
# stay on IAP 4 (v5 drops AppStore.AmazonAppStore and moves iOS to StoreKit 2). Defaults to
# Google Play so `config:all` matches a following build:android; the other builds switch through
# the iap:* tasks before their first unity() call.
$unity_iap_store = :google_play

def unity_iap_version
  case $unity_iap_store
  when :google_play, :ios_v5 then '5.5.0'
  when :amazon_appstore_sdk then '5.0.4'
  else '4.12.2'
  end
end

def unity_iap_v5?
  unity_iap_version.start_with?('5.')
end

def announce_unity_iap
  puts "Unity IAP: #{unity_iap_version} (#{$unity_iap_store})" if purchasing_plugin == :unity_purchasing
end

namespace :iap do
  task(:v4) { refuse_play_upload('WebGL'); $unity_iap_store = :v4; announce_unity_iap }
  # iOS builds stay on IAP 4 unless IOS_IAP=5, which reports StoreKit 2 purchases to Teak
  # and needs Teak 4.3.18 or newer.
  task :ios do
    refuse_play_upload('iOS')
    $unity_iap_store = ENV['IOS_IAP'].to_s == '5' ? :ios_v5 : :v4
    announce_unity_iap
  end
  # Gets build:android's amazon? arg. Re-enabled each run so every Android task in one
  # invocation picks its own store.
  task :android, [:amazon?] do |t, args|
    amazon = args[:amazon?].to_s == 'true'
    refuse_play_upload('Amazon') if amazon
    $unity_iap_store = if !amazon then :google_play
                       elsif use_appstore_sdk? then :amazon_appstore_sdk
                       else :v4
                       end
    announce_unity_iap
    t.reenable
  end
end

ANDROID_BUILD_PREREQS = [:'iap:android', :'android:dependencies', :warnings_as_errors].freeze

# Writes AdditionalDependencies.xml with amazon-appstore-sdk for the duration of the
# build:amazon invocation, then restores both it and AndroidResolverDependencies.xml in ensure.
def with_appstore_sdk
  additional_deps_path = File.join(PROJECT_PATH, 'Assets', 'Editor', 'AdditionalDependencies.xml')
  resolver_deps_path = File.join(PROJECT_PATH, 'ProjectSettings', 'AndroidResolverDependencies.xml')
  original_deps = File.read(additional_deps_path)
  original_resolver = File.read(resolver_deps_path)

  File.write(additional_deps_path, <<~XML)
    <dependencies>
      <androidPackages>
        <!-- Appstore SDK bundles PurchasingListener (so Teak's Amazon store activates) but lacks
             IS_SANDBOX_MODE, forcing the getAppstoreSDKMode() detection path. -->
        <androidPackage spec="com.amazon.device:amazon-appstore-sdk:#{AMAZON_APPSTORE_SDK_VERSION}" />
      </androidPackages>
    </dependencies>
  XML

  yield
ensure
  File.write(additional_deps_path, original_deps)
  File.write(resolver_deps_path, original_resolver)
end

def teak_sdk_version
  teak_version_file = File.join(PROJECT_PATH, 'Assets', 'Teak', 'TeakVersion.cs')
  unless File.file?(teak_version_file)
    base = Dir.glob('Library/PackageCache/io.teak.unity.sdk*').first || '../teak-unity/temp-upm-build'
    teak_version_file = File.join(base, 'Runtime', 'TeakVersion.cs')
  end

  File.read(teak_version_file).match(/return "(.*)"/).captures[0]
end

#
# Template parameters
#
def template_parameters(creds = credentials)
  creds.merge(
    app_name: "#{BUILD_TYPE.capitalize} #{teak_sdk_version}",
    target_api: TARGET_API,
    play_upload: play_upload?
  )
end

#
# Notify when finished
#
at_exit do
  if ci?
    Rake::Task['unity_license:release'].invoke unless Rake.application.current_task.name.start_with?('unity_license')
  else
    success = $ERROR_INFO.nil?
    TerminalNotifier.notify(
      Rake.application.top_level_tasks.join(', '),
      title: 'Teak Unity Cleanroom',
      subtitle: success ? 'Succeeded' : 'Failed',
      sound: success ? 'Submarine' : 'Funk'
    )
  end
end

#
# Helper methods
#
def unity(*args, quit: true, nographics: true)
  require_unity!
  # Otherwise the editor kills the shared adb server, ending other runs' adb sessions.
  %w[AndroidADBKillServerOnExit AndroidADBKillExternalInstance].each do |pref|
    sh "defaults write com.unity3d.UnityEditor5.x #{pref} -int 0", verbose: false
  end
  manifest_parameters = {
    use_unity_purchasing: purchasing_plugin == :unity_purchasing,
    unity_purchasing_version: unity_iap_version,
    use_teak_upm: !using_unitypackage?,
    use_facebook: use_facebook?
  }
  template = File.read(File.join(PROJECT_PATH, 'Templates', unity_version == 2018 ? 'manifest.json.template2018' : 'manifest.json.template'))
  File.write(File.join(PROJECT_PATH, 'Packages', 'manifest.json'),
    Mustache.render(template, manifest_parameters))

  # Keep UNITY_PURCHASING_V5 in lockstep with the manifest version: present iff unity_iap_v5?.
  # Composes with existing .rsp content (e.g. TEAK_NOT_AVAILABLE) rather than clobbering.
  UNITY_COMPILERS.each do |compiler|
    rsp_path = "Assets/#{compiler}.rsp"
    next unless unity_iap_v5? || File.exist?(rsp_path)
    lines = File.exist?(rsp_path) ? File.readlines(rsp_path, chomp: true) : []
    lines.reject! { |l| l.strip == '-define:UNITY_PURCHASING_V5' }
    lines << '-define:UNITY_PURCHASING_V5' if unity_iap_v5?
    File.write(rsp_path, lines.map { |l| "#{l}\n" }.join)
  end

  args.push('-serial', ENV['UNITY_SERIAL'], '-username', ENV['UNITY_EMAIL'], '-password', ENV['UNITY_PASSWORD']) if ci?

  escaped_args = args.map { |arg| Shellwords.escape(arg) }.join(' ')
  log_file = "#{PROJECT_PATH}/unity.#{Rake.application.current_task.name.sub(':', '-')}.log"
  begin
    ENV['JAVA_HOME'] = "#{UNITY_HOME}/PlaybackEngines/AndroidPlayer/OpenJDK"
    sh "#{UNITY_HOME}/Unity.app/Contents/MacOS/Unity -logFile #{log_file}#{quit ? ' -quit' : ''}#{nographics ? ' -nographics' : ''} -batchmode -projectPath #{PROJECT_PATH} #{escaped_args}", verbose: false
  rescue RuntimeError => _e
    hax_parse_log(log_file)
    abort "Unity errors in #{log_file}\n\t#{"subl://open?url=file://#{log_file}".pale}"
  end
end

def fastlane(*args, env: {})
  escaped_args = args.map { |arg| Shellwords.escape(arg) }.join(' ')
  sh "#{env.map { |k, v| "#{k}='#{v}'" }.join(' ')} bundle exec fastlane #{escaped_args}", verbose: false
end

def with_defined(defines)
  UNITY_COMPILERS.each do |compiler|
    File.open("Assets/#{compiler}.rsp", 'w') do |f|
      defines.each do |define|
        f.puts "-define:#{define}"
      end
    end
  end

  yield
ensure
  File.delete(*Dir['Assets/*.rsp*'])
end

def without_teak_available
  with_defined(['TEAK_NOT_AVAILABLE']) do
    yield
  end
end

def with_kms_decrypt(file, &block)
  current_task = Rake.application.current_task
  Rake::Task['kms:decrypt'].invoke(file)
  Rake.application.current_task = current_task
  yield file
  File.delete file
end

# Xcode 27 can't build anything targeting below iOS 15.0.
XCODE27_MIN_IOS = '15.0'.freeze

# Some of the Firebase pods still declare 9-13. Raises those in the Pods project; targets already at
# or above the floor are left alone.
POD_TARGETS_MARKER = '# teak-cleanroom: raise pod deployment targets'.freeze

def raise_pod_deployment_targets(podfile)
  contents = File.read(podfile)
  return if contents.include?(POD_TARGETS_MARKER)

  raise "#{podfile} already has a post_install; merge the deployment-target raise into it by hand" if contents =~ /^\s*post_install\b/

  File.write(podfile, contents.chomp + <<~RUBY)

    #{POD_TARGETS_MARKER}
    post_install do |installer|
      installer.pods_project.targets.each do |target|
        target.build_configurations.each do |config|
          current = config.build_settings['IPHONEOS_DEPLOYMENT_TARGET']
          next if current && Gem::Version.new(current) >= Gem::Version.new('#{XCODE27_MIN_IOS}')

          config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '#{XCODE27_MIN_IOS}'
        end
      end
    end
  RUBY
end

# teak-ios targets below the Xcode 27 floor and compile_xc_framework takes no build settings, so on
# Xcode 27 and later raise it through xcodebuild's environment, unless the caller set their own.
def compile_teak_ios
  command = './compile_xc_framework -d'
  return sh(command) if ENV['XCODE_XCCONFIG_FILE'] || `xcodebuild -version`[/^Xcode (\d+)/, 1].to_i < 27

  Dir.mktmpdir do |dir|
    xcconfig = File.join(dir, 'min-ios.xcconfig')
    File.write(xcconfig, "IPHONEOS_DEPLOYMENT_TARGET = #{XCODE27_MIN_IOS}\n")
    sh({ 'XCODE_XCCONFIG_FILE' => xcconfig }, command)
  end
end

def print_build_msg(platform, args = nil)
  require_unity!
  build_msg = <<~BUILD_MSG
    #{'-' * 80}
    Building #{PACKAGE_NAME} - #{platform} - #{BUILD_TYPE.capitalize}
    Unity Location: #{UNITY_HOME}
    Teak SDK: #{teak_sdk_version}#{"\n" + args.map { |k, v| "#{k}: #{v}" }.join(', ') if args}
    #{'-' * 80}
  BUILD_MSG
  puts build_msg.cyan
end

# BuildPlayer args for a Google Play upload bundle. Never debuggable, so no --debug.
def play_upload_args(output, amazon: false)
  abort 'PLAY_UPLOAD is Google Play only' if amazon
  ['--aab', output, '--version-code', ENV.fetch('PLAY_VERSION_CODE')]
end

# The Android package and Firebase client go in at build time, since Amazon and Google Play differ.
def write_android_build_assets(amazon: false)
  FileUtils.rm_f('teak-unity-cleanroom.apk')
  params = template_parameters(android_credentials(amazon: amazon))

  template = File.read(File.join(PROJECT_PATH, 'Templates', 'TeakSettings.asset.template'))
  File.write(File.join(PROJECT_PATH, 'Assets', 'Resources', 'TeakSettings.asset'), Mustache.render(template, params))

  template = File.read(File.join(PROJECT_PATH, 'Templates', 'AndroidManifest.xml.template'))
  File.write(File.join(PROJECT_PATH, 'Assets', 'Plugins', 'Android', 'AndroidManifest.xml'), Mustache.render(template, params))

  template = File.read(File.join(PROJECT_PATH, 'Templates', 'cleanroom_values.xml.template'))
  FileUtils.mkdir_p(File.join(PROJECT_PATH, 'Assets', 'Plugins', 'Android', 'teak-resources.androidlib', 'res', 'values'))
  File.write(File.join(PROJECT_PATH, 'Assets', 'Plugins', 'Android', 'teak-resources.androidlib', 'res', 'values', 'cleanroom_values.xml'), Mustache.render(template, params))

  FileUtils.mkdir_p(File.join(PROJECT_PATH, 'Assets', 'Plugins', 'Android', 'teak-resources.androidlib', 'assets'))
  File.write(File.join(PROJECT_PATH, 'Assets', 'Plugins', 'Android', 'teak-resources.androidlib', 'assets', 'api_key.txt'), TEAK_CREDENTIALS[BUILD_TYPE][:adm_key])
end

#
# Tasks
#
# Keeps script/ios-builds' and script/android-builds' output, which outlives the tree's next reset.
task :clean do
  sh 'git clean -fdx -e /build/ios-builds/ -e /build/android-builds/', verbose: false unless ci?
end

# Global Xcode state is shared by every worktree and Unity export on this machine.
# Opt-in only: nothing depends on this task.
namespace :clean do
  task :xcode do
    xcode_artifacts = File.expand_path('~/Library/Developer/Xcode/')
    FileUtils.rm_rf Dir[File.join(xcode_artifacts, 'DerivedData', 'Unity-iPhone-*')]
    FileUtils.rm_rf Dir[File.join(xcode_artifacts, 'Archives', '**', 'teak-unity-cleanroom*')]
  end
end

task :warnings_as_errors do
  UNITY_COMPILERS.each do |compiler|
    File.open("Assets/#{compiler}.rsp", 'w') do |f|
      # f.puts '-warnaserror+'
    end
  end
end

namespace :pilot do
  task :list do
    fastlane 'pilot', 'list', '--app_identifier', 'io.teak.app.unity.prod', '-u', 'pat@teak.io', env: { FASTLANE_ITC_TEAM_ID: '95841023' }
  end

  task :add, [:email] do |t, args|
    fastlane 'pilot', 'add', args[:email], '-g', 'Teak', '--app_identifier', 'io.teak.app.unity.prod', '-u', 'pat@teak.io', env: { FASTLANE_ITC_TEAM_ID: '95841023' }
  end
end

namespace :unity_license do
  task :acquire do
    return unless ci?

    without_teak_available do
      unity '-executeMethod', 'BuildPlayer.CheckLicense', PACKAGE_NAME, nographics: false
    end
  end

  task :release do
    return unless ci?

    without_teak_available do
      begin
        sh "#{UNITY_HOME}/Unity.app/Contents/MacOS/Unity -batchmode -quit -returnlicense", verbose: false
      rescue StandardError
        nil
      end
      puts 'Released Unity license...'
    end
  end
end

namespace :prime31 do
  task :import do
    `openssl enc -md MD5 -d -aes-256-cbc -in kms/encrypted_prime31_plugin.data -out Prime31_IAP.unitypackage -k #{kms_key}`

    without_teak_available do
      unity '-importPackage', 'Prime31_IAP.unitypackage'
    end

    File.delete('Prime31_IAP.unitypackage')
  end

  task :encrypt, [:path] do |_, args|
    prime31_path = args[:path] || '../IAPAndroid_3.9.unitypackage'
    `openssl enc -md MD5 -aes-256-cbc -in #{prime31_path} -out kms/encrypted_prime31_plugin.data -k #{kms_key}`
  end
end

namespace :facebook do
  task :import do
    sdk_name = "facebook-unity-sdk-#{ENV.fetch('FACEBOOK_SDK_VERSION', '19.0.0')}"
    url = "https://lookaside.facebook.com/developers/resources/?id=#{sdk_name}.zip"
    tmpdir = Dir.mktmpdir
    begin
      cd tmpdir, verbose: false do
        sh "curl --fail #{url} -L -o FacebookUnitySDK.zip", verbose: false
        sh 'unzip -q FacebookUnitySDK.zip && rm FacebookUnitySDK.zip', verbose: false
      end

      without_teak_available do
        unity '-importPackage', "#{tmpdir}/#{sdk_name}/FacebookSDK/#{sdk_name}.unitypackage"
      end
    ensure
      FileUtils.remove_entry tmpdir
    end
  end
end

namespace :firebase do
  task :import do
    without_teak_available do
      unity '-ignorecompilererrors', '-importPackage', "#{PROJECT_PATH}/GooglePackages/FirebaseMessaging.unitypackage"
    end
  end
end

namespace :teak do
  task :import do
    without_teak_available do
      unity '-importPackage', 'Teak.unitypackage'
    end if using_unitypackage?
  end
end

namespace :package do
  task upm: [:clean] do
    #empty
  end

  task download: [:clean] do
    fastlane 'sdk'
  end

  task copy: [:clean] do
    fastlane 'sdk', env: { FL_TEAK_SDK_SOURCE: ENV.fetch('FL_TEAK_SDK_SOURCE', "#{PROJECT_PATH}/../teak-unity/") }
  end

  task build: [:clean] do
    Rake::Task['package:build:ios'].invoke(true)
    Rake::Task['package:build:android'].invoke(true)
    Rake::Task['package:build:unity'].invoke
  end

  namespace :build do
    task :ios, [:skip_unity?] => %i[clean] do |_, args|
      cd "#{PROJECT_PATH}/../teak-ios/", verbose: false do
        compile_teak_ios
      end

      Rake::Task['package:build:unity'].invoke unless args[:skip_unity?]
    end

    task :android, [:skip_unity?] => %i[clean] do |_, args|
      cd "#{PROJECT_PATH}/../teak-android/", verbose: false do
        sh "./gradlew assembleDebug"
      end

      Rake::Task['package:build:unity'].invoke unless args[:skip_unity?]
    end

    task :unity do
      cd "#{PROJECT_PATH}/../teak-unity/", verbose: false do
        sh "BUILD_TYPE=Debug BUILD_LOCAL=true NOTIFY=false rake"
      end

      Rake::Task['package:copy'].invoke
    end
  end

  task :import do
    Rake::Task['firebase:import'].invoke
    Rake::Task['teak:import'].invoke
    Rake::Task['prime31:import'].invoke if purchasing_plugin == :prime_31
    Rake::Task['facebook:import'].invoke if use_facebook?
  end
end

namespace :verify do
  desc 'One-shot UPM consumption check: resolve Teak via UPM, import EDM, build a debug-signed APK'
  task upm: %w[package:upm firebase:import config:all build:android:local]
end

namespace :config do
  task all: %i[id settings apple_team_id] do
    announce_unity_iap
  end

  task :id do
    without_teak_available do
      unity '-executeMethod', 'BuildPlayer.SetBundleId', PACKAGE_NAME
    end
  end

  task :apple_team_id do
    without_teak_available do
      unity '-executeMethod', 'BuildPlayer.SetAppleTeamId', '7FLZTACJ82' # TODO: Pull from Fastlane
    end
  end

  task :settings do
    template = File.read(File.join(PROJECT_PATH, 'Templates', 'TeakSettings.asset.template'))
    File.write(File.join(PROJECT_PATH, 'Assets', 'Resources', 'TeakSettings.asset'), Mustache.render(template, template_parameters))

    # Each Firebase project has its own google-services.json. Prod is on its own project; dev and Play dev share one.
    cp File.join(PROJECT_PATH, 'Templates', "google-services.#{prod? ? 'prod' : 'dev'}.json"), File.join(PROJECT_PATH, 'Assets', 'google-services.json')

    if use_facebook?
      mkdir_p File.join(PROJECT_PATH, 'Assets', 'FacebookSDK', 'SDK', 'Resources')
      template = File.read(File.join(PROJECT_PATH, 'Templates', 'FacebookSettings.asset.template'))
      File.write(File.join(PROJECT_PATH, 'Assets', 'FacebookSDK', 'SDK', 'Resources', 'FacebookSettings.asset'), Mustache.render(template, template_parameters))
    end
  end
end

namespace :android do
  task :dependencies do
    unity '-buildTarget', 'Android', '-executeMethod', 'BuildPlayer.ResolveDependencies', quit: false, nographics: false
  end
end

namespace :build do
  task :android, [:amazon?] => ANDROID_BUILD_PREREQS do |_, args|
    build_amazon = args[:amazon?] ? args[:amazon?].to_s == 'true' : false
    write_android_build_assets(amazon: build_amazon)

    additional_args = ['--android-id', android_credentials(amazon: build_amazon)[:package_name]]

    if play_upload?
      additional_args.concat(play_upload_args('teak-unity-cleanroom.aab', amazon: build_amazon))
    elsif !prod? && !android_minify?
      additional_args.concat(['--debug'])
    end

    additional_args.concat(['--minify']) if android_minify?
    additional_args.concat(stripping_args)

    additional_args.concat(['--define', 'AMAZON']) if build_amazon
    additional_args.concat(['--define', 'USE_PRIME31']) if use_prime31?
    additional_args.concat(['--define', 'USE_UNITY_IAP']) if use_unity_iap?
    additional_args.concat(['--define', 'UNITY_FACEBOOK']) if use_facebook?
    additional_args.concat(['--il2cpp']) if android_il2cpp?

    print_build_msg 'Android', Package: android_credentials(amazon: build_amazon)[:package_name], Store: build_amazon ? 'Amazon' : 'Google Play', AppstoreSDK: (build_amazon && use_appstore_sdk? ? AMAZON_APPSTORE_SDK_VERSION : 'off'), Args: additional_args

    # This appeared when using Facebook SDK 7.17.2
    # When the file is deleted, it appears again during the build process
    # Writing an empty JAR file suppresses it
    if File.exist? 'Assets/Plugins/Android/com.google.zxing.core-3.3.3.jar'
      File.delete 'Assets/Plugins/Android/com.google.zxing.core-3.3.3.jar'
      Dir.mktmpdir do |dir|
        sh "jar -cf Assets/Plugins/Android/com.google.zxing.core-3.3.3.jar -C #{dir}/ ."
      end
    end

    with_kms_decrypt SIGNING_KEY do
      unity '-buildTarget', 'Android', '-executeMethod', 'BuildPlayer.Android', '--api', TARGET_API, '--keystore', File.join(PROJECT_PATH, SIGNING_KEY), *additional_args
      sh "keytool -list -v -alias alias_name -storepass pointless -keystore #{File.join(PROJECT_PATH, SIGNING_KEY)}"
    end
  end

  namespace :android do
    task local: ANDROID_BUILD_PREREQS do
      write_android_build_assets

      # Shared by every checkout, and listed in Teak SDK - Dev's Android fingerprints, so a local build
      # verifies for the dev shortlink domain.
      debug_keystore = File.join(PROJECT_PATH, 'signing', 'debug.keystore')
      # Unity gets it in its environment: its log records the command line.
      ENV[DEBUG_KEYSTORE_PASSWORD_ENV] = debug_keystore_password

      # A debug-signed upload bundle is only good as a compile check: the first Play upload's key
      # becomes the app's upload key, so the file name says what signed it.
      additional_args = if play_upload? then play_upload_args('teak-unity-cleanroom.debug-signed.aab')
                        else android_minify? ? [] : ['--debug']
                        end
      additional_args.concat(['--android-id', ANDROID_PACKAGE_NAME])
      additional_args.concat(['--minify']) if android_minify?
      additional_args.concat(stripping_args)
      additional_args.concat(['--define', 'USE_UNITY_IAP']) if use_unity_iap?
      additional_args.concat(['--define', 'UNITY_FACEBOOK']) if use_facebook?
      additional_args.concat(['--il2cpp']) if android_il2cpp?

      print_build_msg 'Android (local/debug-signed)', Package: ANDROID_PACKAGE_NAME, Args: additional_args

      unity '-buildTarget', 'Android', '-executeMethod', 'BuildPlayer.Android', '--api', TARGET_API, '--keystore', debug_keystore,
            '--keystore-pass-env', DEBUG_KEYSTORE_PASSWORD_ENV, *additional_args
    end
  end

  task :amazon do
    if use_appstore_sdk?
      with_appstore_sdk { Rake::Task['build:android'].invoke('true') }
    else
      Rake::Task['build:android'].invoke('true')
    end
  end

  task ios: ['ios:all']

  task webgl: %i[iap:v4 warnings_as_errors] do
    raise 'WebGL needs Unity 2020 or newer' unless UNITY_HOME =~ /202\d|[67]000\./

    begin
      tmpdir = Dir.mktmpdir
      FileUtils.mv 'Assets/Plugins/UnityPurchasing', "#{tmpdir}/UnityPurchasing", force: true
      FileUtils.mv 'Assets/Plugins/UnityChannel', "#{tmpdir}/UnityChannel", force: true

      template = File.read(File.join(PROJECT_PATH, 'Templates', 'index.html.template'))
      File.write(File.join(PROJECT_PATH, 'Assets', 'WebGLTemplates', 'FacebookCanvas', 'index.html'),
        Mustache.render(template, template_parameters.merge('utopen' => '{{{', 'utclose' => '}}}')))

      additional_args = []
      additional_args.concat(['--debug']) unless prod?
      additional_args.concat(['--define', 'UNITY_FACEBOOK']) if use_facebook?

      print_build_msg 'WebGL', Args: additional_args

      unity '-buildTarget', 'WebGL', '-executeMethod', 'BuildPlayer.WebGL', *additional_args

      sh '(cd WebGLBuild/; zip -r ../teak-unity-cleanroom.zip .)'
    ensure
      FileUtils.mv "#{tmpdir}/UnityPurchasing", 'Assets/Plugins/UnityPurchasing', force: true
      FileUtils.mv "#{tmpdir}/UnityChannel", 'Assets/Plugins/UnityChannel', force: true
      FileUtils.remove_entry tmpdir
    end
  end
end

namespace :ios do
  task all: %i[build fastlane]

  task :fastlane_match do
    fastlane 'match', 'development' if ci?
  end

  task build: %i[iap:ios warnings_as_errors] do
    FileUtils.rm_f('teak-unity-cleanroom.ipa')
    FileUtils.rm_f('teak-unity-cleanroom.app.dSYM.zip')

    additional_args = ['--ios-lifecycle', IOS_LIFECYCLE, '--ios-sdk', IOS_SDK, '--build-type', BUILD_TYPE]
    additional_args.concat(['--debug']) unless prod?
    additional_args.concat(['--define', 'UNITY_FACEBOOK']) if use_facebook?
    additional_args.concat(stripping_args)

    print_build_msg 'iOS', Args: additional_args

    unity '-buildTarget', 'iOS', '-executeMethod', 'BuildPlayer.iOS', *additional_args

    cd 'Unity-iPhone', verbose: false do
      if File.file?('Podfile')
        raise_pod_deployment_targets('Podfile')
        pod_install
      end
    end
  end

  task fastlane: [:fastlane_match] do
    fastlane 'dev'
  end

  task :ci do
    fastlane 'ci'
  end

  # Debug archive signed for development with automatic signing (the team comes from
  # config:apple_team_id). The device has to be in the team's profiles; ALLOW_PROVISIONING_UPDATES=1
  # lets Xcode register it on the shared team.
  desc 'Archive the exported project for a device (export with IOS_SDK=device first)'
  task :device_app do
    provisioning = if ENV['ALLOW_PROVISIONING_UPDATES'] == '1'
                     %w[-allowProvisioningUpdates -allowProvisioningDeviceRegistration]
                   else
                     []
                   end
    destination = ENV['IOS_DEVICE'] ? "id=#{ENV['IOS_DEVICE']}" : 'generic/platform=iOS'
    FileUtils.rm_rf(IOS_ARCHIVE)
    sh 'xcodebuild', 'archive', '-workspace', 'Unity-iPhone/Unity-iPhone.xcworkspace', '-scheme', 'Unity-iPhone',
       '-configuration', 'Debug', '-destination', destination, '-archivePath', IOS_ARCHIVE,
       '-derivedDataPath', IOS_DERIVED_DATA, 'CODE_SIGN_STYLE=Automatic', *provisioning, verbose: false
  end

  # Ad-hoc signed rather than unsigned: the simulator only gets a push token when the app carries
  # its aps-environment entitlement.
  desc 'Build the exported project for the iOS Simulator (export with IOS_SDK=simulator first)'
  task :simulator_app do
    sh 'xcodebuild', 'build', '-workspace', 'Unity-iPhone/Unity-iPhone.xcworkspace', '-scheme', 'Unity-iPhone',
       '-configuration', 'Debug', '-sdk', 'iphonesimulator', '-destination', 'generic/platform=iOS Simulator',
       '-derivedDataPath', IOS_DERIVED_DATA, 'CODE_SIGN_IDENTITY=-', 'CODE_SIGN_STYLE=Manual', 'PROVISIONING_PROFILE_SPECIFIER=', verbose: false
  end
end

IOS_DERIVED_DATA = File.join(PROJECT_PATH, 'build', 'DerivedData')
IOS_ARCHIVE = File.join(PROJECT_PATH, 'build', 'Archives', 'teak-unity-cleanroom.xcarchive')

# The .app the last iOS build produced: the simulator build, or the signed app in the device archive.
def built_ios_app
  pattern = if IOS_SDK == 'simulator'
              File.join(IOS_DERIVED_DATA, 'Build', 'Products', 'Debug-iphonesimulator', '*.app')
            else
              File.join(IOS_ARCHIVE, 'Products', 'Applications', '*.app')
            end
  Dir.glob(pattern).first or abort "No built app matches #{pattern}"
end

namespace :deploy do
  task :ios do
    sh 'aws s3 cp teak-unity-cleanroom.ipa s3://teak-build-artifacts/unity-cleanroom/teak-unity-cleanroom-`cat TEAK_VERSION`.ipa --acl public-read'
  end

  task :android do
    sh 'aws s3 cp teak-unity-cleanroom.apk s3://teak-build-artifacts/unity-cleanroom/teak-unity-cleanroom-`cat TEAK_VERSION`.apk --acl public-read'
  end

  task :webgl do
    sh "curl --max-time 7 -X POST https://graph-video.facebook.com/#{TEAK_CREDENTIALS[BUILD_TYPE][:teak_app_id]}/assets -F 'access_token=#{fb_upload_token}' -F 'type=UNITY_WEBGL' -F 'asset=@./teak-unity-cleanroom.zip' -F 'comment=#{`cat TEAK_VERSION`}'"
  end

  task :google_play do
    with_kms_decrypt 'supply.key.json' do
      # fastlane 'supply', '--apk', 'teak-unity-cleanroom.apk', '--json_key', 'supply.key.json', '--track', 'internal', '--package_name', PACKAGE_NAME
      # fastlane 'google_play_track_version_codes', '--json_key', 'supply.key.json', '--track', 'internal', '--package_name', PACKAGE_NAME
      fastlane 'android', 'deploy'
    end
  end

  task :testflight do
    fastlane 'ios', 'deploy'
  end
end

namespace :debug do
  task :android do
    Rake::Task['install:android'].invoke(nil, true)
  end

  task :google_play do
    Rake::Task['install:android'].invoke('com.android.vending', true)
  end

  task :amazon do
    Rake::Task['install:android'].invoke('com.amazon.venezia', true)
  end
end

namespace :install do
  task :ios do
    ipa_path = 'teak-unity-cleanroom.ipa'

    begin
      sh "ideviceinstaller --uninstall #{PACKAGE_NAME}"
    rescue StandardError
      nil
    end
    # https://github.com/libimobiledevice/libimobiledevice/issues/510#issuecomment-347175312
    sh "ideviceinstaller --install #{ipa_path}"
  end

  task :android, [:store, :debug] do |_, args|
    apk_path = 'teak-unity-cleanroom.apk'
    installer_package = args[:store] || 'com.android.vending'
    android_package = android_credentials(amazon: installer_package == 'com.amazon.venezia')[:package_name]
    android_destination = '/data/local/tmp/teak-unity-cleanroom.apk'

    devicelist = `AndroidResources/devicelist`.split(',').collect(&:chomp)
    devicelist.each do |device|
      adb = ->(*lambda_args) { sh "adb -s #{device} #{lambda_args.join(' ')}" }

      begin
        adb.call "uninstall #{android_package}"
      rescue StandardError
        nil
      end
      adb.call "push #{apk_path} #{android_destination}"
      adb.call "shell pm install -i #{installer_package} -r #{android_destination}"
      sleep 1
      adb.call "shell rm #{android_destination}"
      adb.call "shell am start -n #{android_package}/com.unity3d.player.UnityPlayerActivity#{" -d teak#{TEAK_CREDENTIALS[BUILD_TYPE][:teak_app_id]}:///?teak_debug=true" if args[:debug]}"
    end
  end

  task :google_play do
    Rake::Task['install:android'].invoke('com.android.vending')
  end

  task :amazon do
    Rake::Task['install:android'].invoke('com.amazon.venezia')
  end

  task :webgl do
    sh 'ruby -run -e httpd WebGlBuild -p 8000'
  end
end

namespace :test do
  desc 'Run the suite unattended on IOS_DEVICE=<udid>, or IOS_SIMULATOR=<udid|booted> with IOS_SDK=simulator'
  task :ios do
    target = if IOS_SDK == 'simulator'
               ['--simulator', ENV.fetch('IOS_SIMULATOR', 'booted')]
             else
               ['--device', ENV.fetch('IOS_DEVICE') { abort 'Set IOS_DEVICE to the device UDID (xcrun xctrace list devices)' }]
             end
    crash_at = ENV['CRASH_AT'] ? ['--crash-at', ENV['CRASH_AT']] : []
    provisioning = ENV['ALLOW_PROVISIONING_UPDATES'] == '1' ? ['--allow-provisioning-updates'] : []
    upgrade = ENV['UPGRADE_FROM'] ? ['--upgrade-from', ENV['UPGRADE_FROM']] : []
    sh SANDBOX_ENV, File.join(PROJECT_PATH, 'script', 'ios-suite'), '--app', built_ios_app, *target, *crash_at,
       *provisioning, *upgrade, verbose: false
  end

  desc 'Run the suite unattended on the attached Android device (ANDROID_SERIAL=<serial> picks one)'
  task :android do
    serial = ENV['ANDROID_SERIAL'] ? ['--serial', ENV['ANDROID_SERIAL']] : []
    upgrade = ENV['UPGRADE_FROM'] ? ['--upgrade-from', ENV['UPGRADE_FROM']] : []
    sh File.join(PROJECT_PATH, 'script', 'android-suite'), '--apk', File.join(PROJECT_PATH, 'teak-unity-cleanroom.apk'),
       '--package', ANDROID_PACKAGE_NAME, *serial, *upgrade, verbose: false
  end

  task :webgl do
    sh 'open http://localhost:8000/?teak_deep_link=%2Ftest%2F2.2.0&foo=bar&teak_rewardlink_id=104128&teak_rewardlink_name=New%20Test%20Suite%20Deep%20Link&teak_channel_name=generic_link&teak_reward_id=1144007127933784064'
  end
end

namespace :kms do
  task :encrypt, [:path] do |_, args|
    raise "Missing keystore to encrypt. 'rake kms:encrypt[/path/to/keystore]'" unless args[:path]

    raise "Could not find file: '#{args[:path]}'" unless File.exist?(args[:path])

    `openssl enc -md MD5 -aes-256-cbc -in #{args[:path]} -out kms/#{File.basename(args[:path])}.data -k #{kms_key}`
  end

  task :decrypt, [:encrypted_file] do |_, args|
    raise "Missing keystore to encrypt. 'rake kms:decrypt[file.to.decrypt]'" unless args[:encrypted_file]

    raise "Could not find file: 'kms/#{args[:encrypted_file]}.data'" unless File.exist?("kms/#{args[:encrypted_file]}.data")

    `openssl enc -md MD5 -d -aes-256-cbc -in kms/#{args[:encrypted_file]}.data -out #{args[:encrypted_file]} -k #{kms_key}`
  end
end

task :hax_test do
  hax_parse_log 'unity.config-id.log'
end

def hax_parse_log(logfile)
  ret = false
  state = :ready
  command_failed = Struct.new(:desc, :command, :stderr).new
  File.foreach(logfile).with_index do |line, _line_num|
    if state == :ready
      if (matches = line.match(/^CommandInvokationFailure:(.*)$/))
        command_failed.desc = matches.captures[0].strip
        state = :command_invokation_failure_start
      elsif /^(-*)CompilerOutput:-stderr(-*)$/.match(line)
        state = :compile_error
      end
    elsif state == :command_invokation_failure_start
      command_failed.command = line.strip
      state = :command_invokation_failure_looking_for_stderr
    elsif state == :command_invokation_failure_looking_for_stderr
      state = :command_invokation_failure_stderr if /^stderr\[$/ =~ line
    elsif state == :command_invokation_failure_stderr
      if /^\]$/ =~ line
        state = :ready
        puts "⚠️  #{command_failed.desc}\n#{command_failed.stderr.join("\n")}\n\t#{command_failed.command.pale}"
        ret = true
      else
        command_failed.stderr ||= []
        command_failed.stderr << line.strip
      end
    elsif state == :compile_error
      if (matches = line.match(/^(.*)error CS([0-9]+): (.*)$/))
        file_line_col, _errno, description = matches.captures
        flc_matches = file_line_col.match(/^(.*)\(([0-9]+),([0-9]+)\): $/)
        file, line, col = flc_matches.captures if flc_matches
        puts "⚠️  #{description}#{" \n\t#{file} (#{line}, #{col})\n\tsubl://open?url=file://#{File.join(PROJECT_PATH, file)}&line=#{line}&column=#{col}".pale unless file_line_col.empty?}"
        ret = true
      end
    end

    # Reset compile error state
    state = :ready if /^(-*)EndCompilerOutput(-*)$/ =~ line
  end
  ret
end
