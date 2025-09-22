function handler(event) {
    var request = event.request;
    var uri = request.uri;

    // Rewrite clean URLs to S3 paths
    // /esports/1001/article-name/ -> /static-site/esports/1001/article-name/index.html
    if (uri.match(/^\/(esports|gaming|sports|hardware|pc-gaming|mobile-gaming|console-gaming)\/\d+\/[^\/]+\/?$/)) {
        request.uri = '/static-site' + uri;
        if (!request.uri.endsWith('/')) {
            request.uri += '/';
        }
        request.uri += 'index.html';
    }
    // Handle category pages: /esports/ -> /static-site/esports/index.html
    else if (uri.match(/^\/(esports|gaming|sports|hardware|pc-gaming|mobile-gaming|console-gaming)\/?$/)) {
        request.uri = '/static-site' + uri;
        if (!request.uri.endsWith('/')) {
            request.uri += '/';
        }
        request.uri += 'index.html';
    }
    // Handle homepage: / -> /static-site/index.html
    else if (uri === '/') {
        request.uri = '/static-site/index.html';
    }

    return request;
}