# frozen_string_literal: true

require 'uri'

# What script/share-preview runs, and what it accepts.
module SharePreview
  # [screenshot name, SharePreview test], in the order they run.
  PREVIEWS = [
    %w[instagram testInstagram],
    %w[messenger testMessenger],
    %w[facebook testFacebook],
    %w[imessage testMessages]
  ].freeze

  # Facebook's post to the account alone. Previewing a URL makes Meta fetch it, so this goes before
  # every preview: that way the post is the URL's first share.
  POST = %w[facebook-post testFacebookPost].freeze

  # The apps a desktop browser run covers.
  DESKTOP = %w[instagram facebook].freeze

  def self.steps(post: false, desktop: false)
    previews = desktop ? PREVIEWS.select { |name, _| DESKTOP.include?(name) } : PREVIEWS
    post ? [POST, *previews] : previews
  end

  # Why url can't be shared, or nil when it can. The driver types it into message fields, where a
  # newline would send it, so it has to be one http(s) URL with no spaces.
  def self.url_problem(url)
    return 'no URL' if url.to_s.empty?
    return 'the URL has a space or a newline in it' if url =~ /[[:space:][:cntrl:]]/

    uri = URI.parse(url)
    uri.is_a?(URI::HTTP) && !uri.host.to_s.empty? ? nil : 'not an http or https URL'
  rescue URI::InvalidURIError
    'not a URL'
  end
end
