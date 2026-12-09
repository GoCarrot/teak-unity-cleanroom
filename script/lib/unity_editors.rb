# frozen_string_literal: true

# Where Unity editors live and which one the project pins, shared by the Rakefile and script/ios-builds.
module UnityEditors
  DIR = '/Applications/Unity/Hub/Editor'

  module_function

  def binary(dir, version) = File.join(dir, version, 'Unity.app', 'Contents', 'MacOS', 'Unity')

  # Installed editor versions, oldest first (6000.9 before 6000.10). Folders without an editor are skipped.
  def installed(dir = DIR)
    Dir.children(dir).select { |v| File.executable?(binary(dir, v)) }
       .sort_by { |v| v.scan(/\d+|[a-z]+/).map { |part| part =~ /\d/ ? [0, part.to_i] : [1, part] } }
  rescue Errno::ENOENT
    []
  end

  # Editor version pinned by ProjectSettings/ProjectVersion.txt, or nil.
  def pinned(project_path)
    version_file = File.join(project_path, 'ProjectSettings', 'ProjectVersion.txt')
    File.read(version_file)[/^m_EditorVersion:\s*(\S+)/, 1] if File.exist?(version_file)
  end
end
