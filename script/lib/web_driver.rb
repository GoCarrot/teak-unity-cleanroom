# frozen_string_literal: true

require 'json'

# The Playwright driver in web-driver/, which works the sites in a desktop browser.
module WebDriver
  DIR = File.expand_path('../../web-driver', __dir__)

  # Installs Playwright and its Chromium when they're missing or out of date.
  def self.install
    package = JSON.parse(File.read(File.join(DIR, 'package.json')))
    have = File.join(DIR, 'node_modules', 'playwright', 'package.json')
    current = File.exist?(have) && JSON.parse(File.read(have))['version'] == package.dig('dependencies', 'playwright')
    run('npm', 'ci', '--ignore-scripts') unless current
    run('npx', 'playwright', 'install', 'chromium')
  end

  def self.run(*cmd)
    system(*cmd, chdir: DIR) or abort "#{cmd.join(' ')} failed in web-driver/"
  end
  private_class_method :run
end
