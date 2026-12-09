# frozen_string_literal: true

require 'open3'

# Finds the files that hold a secret, so a run that types one can show it left no copy behind. It
# reads every file under the roots changed since a time, and looks inside zstd and gzip data too:
# an .xcresult keeps its activities zstd-compressed and Xcode gzips its logs, and a plain grep reads
# nothing in either. It returns paths only, never what it matched.
module SecretScan
  ZSTD = "\x28\xB5\x2F\xFD".b
  GZIP = "\x1F\x8B".b

  module_function

  # Files over this aren't read; they come back in Result#unread so a caller can say so.
  MAX_BYTES = 256 * 1024 * 1024

  Result = Struct.new(:hits, :unread, :read) do
    # Every file the check can't clear: one that holds the secret, or one too big to read.
    def uncleared = hits + unread
  end

  # Scans files under roots modified at or after since. hits are the paths whose bytes (decompressed
  # where they're zstd or gzip) contain secret as UTF-8 or UTF-16.
  def scan(secret, roots, since:, max_bytes: MAX_BYTES)
    needles = forms(secret)
    big, small = files(roots, since).partition { |_, size| size > max_bytes }.map { |set| set.map(&:first) }
    hits = small.select do |path|
      body = contents(path)
      needles.any? { |needle| body.include?(needle) }
    end
    Result.new(hits, big, small.size)
  end

  # XCTest cuts the text in a "Type '…'" activity title to about 20 characters, so a typed secret
  # longer than that is only there in part: the first 12 characters are searched for too.
  PREFIX = 12

  def forms(secret)
    text = secret.dup.force_encoding(Encoding::UTF_8)
    return [secret.b] unless text.valid_encoding?

    [text, text[0, PREFIX]].flat_map { |t| [t.b, t.encode('UTF-16LE').b, t.encode('UTF-16BE').b] }.uniq
  end

  # [path, size] of regular files under roots changed since since. Directories it can't list are passed over: the
  # user temp dir has some that macOS keeps from every process.
  def files(roots, since)
    found = []
    pending = roots.select { |root| File.directory?(root) }
    until pending.empty?
      dir = pending.pop
      children = begin
        Dir.children(dir)
      rescue SystemCallError
        next
      end
      children.each do |name|
        path = File.join(dir, name)
        stat = File.lstat(path)
        if stat.directory?
          pending << path
        elsif stat.file? && stat.mtime >= since
          found << [path, stat.size]
        end
      rescue SystemCallError
        next
      end
    end
    found
  end

  def contents(path)
    raw = File.binread(path)
    head = raw.byteslice(0, 4)
    if head == ZSTD
      out, status = Open3.capture2('zstd', '-dcq', path, binmode: true, err: File::NULL)
      status.success? ? raw + out : raw
    elsif head.byteslice(0, 2) == GZIP
      out, status = Open3.capture2('gzip', '-dc', path, binmode: true, err: File::NULL)
      status.success? ? raw + out : raw
    else
      raw
    end
  rescue SystemCallError
    ''.b
  end
end
